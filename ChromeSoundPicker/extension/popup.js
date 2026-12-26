// The list of devices for the tab in front.
const list = document.getElementById("list"), message = document.getElementById("message");
const keep = document.getElementById("keep"), remember = document.getElementById("remember");
let tab, origin, current = "";

// Asks background.js to do something.
async function ask(request, data) {
  const answer = await chrome.runtime.sendMessage({ request, tabId: tab.id, url: tab.url, ...data });
  if (answer.problem) throw new Error(answer.problem);
  return answer.result;
}

const setSites = async change => {
  const { sites = {} } = await chrome.storage.local.get("sites");
  change(sites);
  await chrome.storage.local.set({ sites });
};
// Stops remembering this site and gives back the access to it.
async function forget() {
  await setSites(sites => delete sites[origin]);
  await chrome.permissions.remove({ origins: [origin + "/*"] }).catch(() => {});
}

// Explains the microphone permission and waits for the answer. Asked once for each site.
const warning = document.getElementById("warning");
async function consent() {
  const { agreed } = await chrome.storage.local.get({ agreed: {} });
  if (agreed[origin]) return true;
  warning.hidden = false;
  document.getElementById("no").focus();
  const yes = await new Promise(done => {
    document.getElementById("yes").onclick = () => done(true);
    document.getElementById("no").onclick = () => done(false);
  });
  warning.hidden = true;
  if (yes) await chrome.storage.local.set({ agreed: { ...agreed, [origin]: true } });
  return yes;
}

function mark() {
  let name = current;
  for (const button of list.children) {
    const chosen = button.dataset.label === current;
    button.setAttribute("aria-pressed", chosen);
    if (chosen) name = button.dataset.name;
  }
  document.getElementById("device").textContent = name;
  keep.hidden = !current;
}

// The same signs as in SoundPicker's menu, from the icon font of Windows. Anything unknown counts as a speaker, as there.
const SIGNS = { Headphones: "\uE7F6", Screen: "\uE7F4", Speaker: "\uE7F5", Windows: "\uE770" };

function addDevice(name, device) {
  const button = document.createElement("button");
  const sign = document.createElement("span");
  sign.className = "sign";
  sign.setAttribute("aria-hidden", "true");
  sign.textContent = device ? SIGNS[device.kind] ?? SIGNS.Speaker : SIGNS.Windows;
  button.append(sign, name);
  button.dataset.label = device?.label ?? "";
  button.dataset.name = name;
  button.addEventListener("click", async () => {
    message.textContent = "";
    if (device && !await consent()) return;
    try {
      await ask("choose", { device });
      current = device?.label ?? "";
      if (remember.checked && device) await setSites(sites => { sites[origin] = { label: device.label }; });
      if (!device) { remember.checked = false; await forget(); }
      mark();
    } catch (error) {
      message.textContent = error.message === "missing"
        ? `Chrome can't find "${name}". Check that it is connected, then open this list again.`
        : `The sound could not be sent to "${name}". Reload the page and try again. Details: ${error.message}`;
    }
  });
  list.append(button);
}

// Remembering needs lasting access to this one site. Chrome asks the user for it.
remember.addEventListener("change", async () => {
  if (!remember.checked) return forget();
  // Saved first, because Chrome may close this list while it asks. Without the access, the entry has no effect.
  const allowed = chrome.permissions.request({ origins: [origin + "/*"] });
  await setSites(sites => { sites[origin] = { label: current }; });
  if (!await allowed.catch(() => false)) { remember.checked = false; await forget(); }
});

(async () => {
  [tab] = await chrome.tabs.query({ active: true, lastFocusedWindow: true });
  // Chrome lets only secure pages choose a device.
  if (!/^https:|^http:\/\/(localhost|127\.0\.0\.1)[:/]/.test(tab?.url ?? "")) {
    message.textContent = "This doesn't work on this page. Chrome allows it only on websites with a secure address (https).";
    return;
  }
  origin = new URL(tab.url).origin;
  for (const place of document.querySelectorAll(".site")) place.textContent = new URL(origin).hostname.replace(/^www\./, "");
  try {
    let found = await ask("open");
    if (found.ask) {
      message.textContent = "";
      if (!await consent()) { message.textContent = "Without this permission, the devices can't be listed."; return; }
      found = await ask("open");
    }
    current = found.current;
    addDevice("Same as Windows", null);
    for (const device of found.devices) addDevice(device.name, device);
    remember.checked = !!found.remembered && await chrome.permissions.contains({ origins: [origin + "/*"] });
    message.textContent = found.all ? "Showing all devices, because the connection to SoundPicker isn't set up. See README.md." : "";
    mark();
  } catch (error) {
    message.textContent = "The devices could not be listed on this page. Reload it and try again. Details: " + error.message;
  }
})();
