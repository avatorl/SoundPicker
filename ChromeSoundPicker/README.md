# ChromeSoundPicker

An optional add-on to [Sound Picker](../README.md). It is a small Chrome extension: choose the speakers or headphones for the video and audio on one page, while everything else on the PC keeps playing where it was.

<img src="../images/chrome-add-on.png" width="760" alt="Two pictures of the list in Chrome: choosing a device for the page, and the warning about the microphone permission">

*The picture shows made-up devices and a made-up site.*

## Use

- Click the button and choose a device. **Same as Windows** goes back to the normal device.
- The list shows the devices that are connected and ticked in SoundPicker, with the names and icons used there: headphones, speaker, or TV and screen. If an icon is wrong, correct the type in SoundPicker's settings.
- The choice lasts until you reload or leave the page, unless you tick **Always use ...**.
- The button shows where the page plays: blue headphones, a green speaker or a purple TV for the device you chose, and grey for the normal device.

### What "Always use ..." means

The box names the device you chose in this list and the site you are on, for example **Always use Travel Headphones on videos.example**. Tick it, and the extension remembers the chosen device for that whole site. Every time you open or reload a page there, its sound goes to that device by itself, without a click. Other sites are not affected, and changing the device in Sound Picker or Windows later makes no difference here.

- When you tick it, Chrome asks whether the extension may access that site. It needs this to notice that you opened the site. If you refuse, nothing is remembered.
- If you choose another device while the box is ticked, that one is remembered instead.
- If the device is not connected, the sound plays on the normal device.
- The site gets the short microphone permission described below each time a page opens there.
- To stop it, untick the box or choose **Same as Windows**.

## The microphone permission

Chrome lets a site switch its sound device only while the site may use the microphone. So the extension gives the site that permission, switches, and takes it back at once. This usually takes less than a second, and about a second when a Bluetooth device wakes up. It happens again when a new video starts on that page.

**In that moment, the site could turn on the microphone.** The extension explains this and asks before the first switch on each site. Without your consent it never gives the permission.

## Install

The extension comes with the [Sound Picker download](https://github.com/avatorl/SoundPicker/releases/latest), version 1.22.0 or later. It is not in the Chrome Web Store, so you load it from its folder. Chrome calls this an "unpacked" extension.

1. Keep the folder `ChromeSoundPicker` next to `SoundPicker.exe`. Chrome uses the files there.
2. Start Sound Picker once. That connects it to Chrome. Later, it doesn't have to be running for the extension to work.
3. In Chrome, open `chrome://extensions` and switch on **Developer mode** at the top right.
4. Click **Load unpacked** and choose the folder `ChromeSoundPicker`.
5. To keep its button visible, click the puzzle piece at the top right of Chrome, then the pin next to **ChromeSoundPicker**.
6. Reload the pages that were already open.

**To update**, replace the files together with those of Sound Picker, and click the reload arrow of the extension in `chrome://extensions`.

**If you move the folder**, start Sound Picker once from the new place, and load the extension from there.

**To remove it**, click **Remove** in `chrome://extensions`, delete the folder `ChromeSoundPicker`, and start Sound Picker once. That also removes the connection to Chrome.

Without the connection to Sound Picker, the extension still works, but lists all sound devices.

## Good to know

- It works for normal video and audio players. Sites that create their sound in another way (Web Audio, such as many games) and players embedded from another site are not switched.
- It works only on secure sites (`https`).

## Technical details

| File | Purpose |
|---|---|
| `extension/background.js` | Permission, device search, remembered sites |
| `extension/signs.js` | The signs for headphones, speakers and screens |
| `extension/page.js` | Switches the players in the page |
| `extension/popup.html`, `popup.css`, `popup.js` | The list and the warning |
| `../ChromeAddOn.cs` | The part of Sound Picker that tells the extension which devices to show |

When the list is opened, Chrome starts a second copy of `SoundPicker.exe` for a moment. It reads the settings, answers with the devices, and ends. It has no window and changes nothing. This is Chrome's [native messaging](https://developer.chrome.com/docs/extensions/develop/concepts/native-messaging).

For this, Sound Picker adds an entry for the current user at `HKCU\Software\Google\Chrome\NativeMessagingHosts\chromesoundpicker.helper`. It refers to a small file next to Sound Picker's log. Only this extension may use it. Nothing is sent over the internet.
