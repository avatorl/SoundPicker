// These functions run inside the page. Each must stand alone, because Chrome copies them there one by one.

// Lists the output devices with their names. The numbers (IDs) are different for every site.
async function listOutputs() {
  const all = await navigator.mediaDevices?.enumerateDevices() ?? [];
  return all.filter(d => d.kind === "audiooutput" && d.label && d.deviceId !== "default" && d.deviceId !== "communications")
    .map(d => ({ id: d.deviceId, label: d.label }));
}

// Sends all video and audio of the page to a device. Answers with a problem, or nothing.
async function setOutput(id, label) {
  const state = window[Symbol.for("ChromeSoundPicker")] ??= { id: "", label: "", waiting: new Set(), tried: new WeakSet(), loose: [], play: null };
  const before = { id: state.id, label: state.label };
  state.apply = async () => {
    const media = [...document.querySelectorAll("video, audio"), ...state.waiting, ...state.loose.map(r => r.deref()).filter(Boolean)];
    state.waiting.clear();
    // Parts of the page that belong to the same site.
    for (const frame of document.querySelectorAll("iframe")) try { media.push(...frame.contentDocument.querySelectorAll("video, audio")); } catch {}
    // Each one only once, because two switches at the same time cancel each other. Chrome can also cancel one while a sound is
    // just starting; then it is tried again. All are waited for, so that one failure doesn't stop the others.
    const change = async m => {
      for (let attempt = 0; m.sinkId !== state.id; attempt++) {
        try { await m.setSinkId(state.id); } catch (error) {
          if (error.name !== "AbortError" || attempt === 2) throw error;
          await new Promise(done => setTimeout(done, 100));
        }
      }
    };
    const failed = (await Promise.allSettled([...new Set(media)].map(change))).find(r => r.status === "rejected");
    if (failed) throw failed.reason;
  };
  if (!state.play) {
    // Watches for something that starts to play later on another device. Some sites play sound without placing it on the page,
    // so the command "play" itself is watched too. Each is reported once, so that a failure can't repeat forever.
    const notice = media => {
      if (!(media instanceof HTMLMediaElement) || media.sinkId === state.id || state.tried.has(media)) return;
      state.tried.add(media);
      state.waiting.add(media);
      document.dispatchEvent(new Event("chromesoundpicker-new"));
    };
    state.play = HTMLMediaElement.prototype.play;
    HTMLMediaElement.prototype.play = function () {
      // Remembered without keeping it in memory, so that it follows when another device is chosen later.
      if (!this.isConnected && !state.loose.some(r => r.deref() === this)) state.loose = [...state.loose.filter(r => r.deref()), new WeakRef(this)];
      notice(this);
      return state.play.call(this);
    };
    document.addEventListener("play", event => notice(event.target), true);
  }
  Object.assign(state, { id, label, tried: new WeakSet() });
  try {
    // Tries the device on a silent element first, so that a problem shows up even if nothing is on the page yet.
    await new Audio().setSinkId(id);
    await state.apply();
  } catch (error) {
    Object.assign(state, before);
    return error.name;
  }
}

// Does the same for what has started since.
function setOutputAgain() {
  return window[Symbol.for("ChromeSoundPicker")]?.apply().catch(() => {});
}

// Passes the news from the page on to background.js. Runs beside the page, because only there the extension can be reached.
function reportNewMedia() {
  if (globalThis.soundPickerReports) return;
  globalThis.soundPickerReports = true;
  document.addEventListener("chromesoundpicker-new", () => { if (chrome.runtime?.id) chrome.runtime.sendMessage({ request: "more" }); });
}

// The name of the device in use on this page, or nothing.
function currentOutput() {
  return window[Symbol.for("ChromeSoundPicker")]?.label ?? "";
}
