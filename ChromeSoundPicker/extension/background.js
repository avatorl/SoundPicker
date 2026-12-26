// Finds the chosen device in a page, sends the page's sound there, and does the same again on sites that are remembered.
importScripts("page.js", "signs.js");

const HELPER = "chromesoundpicker.helper";
const run = async (tabId, func, ...args) =>
  (await chrome.scripting.executeScript({ target: { tabId }, world: "MAIN", injectImmediately: true, func, args }))[0].result;

// Chrome shows a page the names of sound devices, and lets it switch to one, only if the page may use the microphone. So the
// site gets that permission for the moment of switching, and it is taken back at once. The sound stays on the chosen device.
// WARNING: for that moment, usually well under a second, the site could switch the microphone on. The list explains this and
// asks first, once for each site; without that consent nothing is done here. "finally" makes sure that it is withdrawn.
let queue = Promise.resolve();
const agreed = async url => !!(await chrome.storage.local.get({ agreed: {} })).agreed[new URL(url).origin];
function withPermission(url, work) {
  // One at a time, because taking back the permission applies to all sites together.
  const turn = queue.then(async () => {
    if (!await agreed(url)) throw new Error("not agreed");
    const { setting } = await chrome.contentSettings.microphone.get({ primaryUrl: url });
    try {
      if (setting !== "allow") {
        // Chrome wants a pattern without the port number here.
        const { protocol, hostname } = new URL(url);
        await chrome.contentSettings.microphone.set({ primaryPattern: `${protocol}//${hostname}/*`, setting: "allow" });
      }
      return await work();
    } finally {
      // Removes only what this extension set. The user's own choice for the site is untouched and counts again.
      await chrome.contentSettings.microphone.clear({});
    }
  });
  queue = turn.catch(() => {});
  return turn;
}
// If Chrome was closed in exactly that moment, the permission would remain. So it is also withdrawn at every start.
chrome.runtime.onStartup.addListener(() => chrome.contentSettings.microphone.clear({}));
chrome.runtime.onInstalled.addListener(() => chrome.contentSettings.microphone.clear({}));

// The devices to offer: those ticked in SoundPicker, or all if it isn't connected.
async function devices(tabId, url) {
  try {
    const reply = await chrome.runtime.sendNativeMessage(HELPER, {});
    if (reply?.devices) return { devices: reply.devices, all: false };
  } catch {}
  // Without SoundPicker, the names must come from the page, and that needs the user's consent.
  if (!await agreed(url)) return { devices: [], ask: true };
  return { devices: (await withPermission(url, () => run(tabId, listOutputs))).map(d => ({ name: d.label, label: d.label })), all: true };
}

// The colours of the button: blue headphones and green speakers, as in SoundPicker's settings, but bright enough for a light
// and a dark toolbar.
const COLOURS = { Headphones: "#1a6fd4", Speaker: "#1d8a4a", Screen: "#7a4fc4" };

// Shows on the button, for this tab only, where its sound goes: the sign of the device in its colour, or grey for the normal
// device. Chrome goes back to grey by itself when another page is loaded, because the choice ends then too.
async function showOnButton(tabId, device) {
  if (!device) {
    await chrome.action.setIcon({ tabId, path: "icon-grey.png" });
    return chrome.action.setTitle({ tabId, title: chrome.runtime.getManifest().action.default_title });
  }
  const kind = COLOURS[device.kind] ? device.kind : "Speaker", imageData = {};
  for (const size of [16, 24, 32, 48]) {
    const pen = new OffscreenCanvas(size, size).getContext("2d");
    pen.fillStyle = COLOURS[kind];
    pen.roundRect(0, 0, size, size, size * .2);
    pen.fill();
    pen.fillStyle = pen.strokeStyle = "white";
    if (kind === "Speaker") {
      // Windows' own sign has too many fine lines for this size, so a simpler one is drawn: a box with two round openings.
      const part = size / 16, circle = (y, radius) => { pen.beginPath(); pen.arc(8 * part, y * part, radius * part, 0, 7); pen.fill(); };
      pen.fillRect(4 * part, 2 * part, 8 * part, 12 * part);
      pen.fillStyle = COLOURS[kind];
      circle(4.8, 1.3);
      circle(9.8, 2.7);
    } else {
      // The signs have thin lines, so they are made a little bolder to stay readable.
      pen.lineWidth = size * .035;
      pen.font = `${size * .78}px "Segoe MDL2 Assets"`;
      pen.textAlign = "center";
      const sign = SIGNS[kind], { actualBoundingBoxAscent: above, actualBoundingBoxDescent: below } = pen.measureText(sign);
      const line = (size + above - below) / 2;   // puts the middle of the sign in the middle of the button
      pen.fillText(sign, size / 2, line);
      pen.strokeText(sign, size / 2, line);
    }
    imageData[size] = pen.getImageData(0, 0, size, size);
  }
  await chrome.action.setIcon({ tabId, imageData });
  await chrome.action.setTitle({ tabId, title: `This page plays on ${device.name ?? device.label}` });
}

// Sends the sound of the page to a device; without one, back to the normal device of Windows.
async function choose(tabId, url, device) {
  await send(tabId, url, device);
  await showOnButton(tabId, device).catch(() => {});   // only a picture, so a failure must not count as one of the sound
}
async function send(tabId, url, device) {
  if (!device) return run(tabId, setOutput, "", "");
  await withPermission(url, async () => {
    // Chrome sometimes adds something to the name, such as "(Bluetooth)".
    const found = (await run(tabId, listOutputs)).find(d => d.label === device.label || d.label.startsWith(device.label + " ("));
    if (!found) throw new Error("missing");
    const problem = await run(tabId, setOutput, found.id, device.label);
    if (problem) throw new Error(problem);
  });
  // Tells this script when something new starts to play, because that needs the permission again.
  await chrome.scripting.executeScript({ target: { tabId }, injectImmediately: true, func: reportNewMedia });
}

// Requests from the list that opens with the button.
const requests = {
  async open({ tabId, url }) {
    const { sites = {} } = await chrome.storage.local.get("sites");
    return { ...await devices(tabId, url), current: await run(tabId, currentOutput), remembered: sites[new URL(url).origin]?.label ?? "" };
  },
  choose: ({ tabId, url, device }) => choose(tabId, url, device),
};
chrome.runtime.onMessage.addListener((message, sender, answer) => {
  // From a page: something new has started to play there.
  if (message.request === "more") {
    if (sender.tab) withPermission(sender.url, () => run(sender.tab.id, setOutputAgain)).catch(() => {});
    return;
  }
  requests[message.request](message).then(result => answer({ result: result ?? {} }), error => answer({ problem: error.message }));
  return true;   // the answer comes later
});

// A remembered site is loading: choose its device again. Chrome tells the address only of sites the user has allowed.
chrome.tabs.onUpdated.addListener(async (tabId, change, tab) => {
  if (change.status !== "loading" || !tab.url?.startsWith("https://")) return;
  const { sites = {} } = await chrome.storage.local.get("sites");
  const origin = new URL(tab.url).origin, site = sites[origin];
  if (!site) return;
  // If the device isn't connected, or the page was left, the sound just plays on the normal device.
  await choose(tabId, tab.url, site).catch(() => {});
});
