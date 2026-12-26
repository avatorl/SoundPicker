# ChromeSoundPicker

An optional add-on to [Sound Picker](../README.md). It is a small Chrome extension: choose the speakers or headphones for the video and audio on one page, while everything else on the PC keeps playing where it was.

<img src="../images/chrome-add-on.png" width="760" alt="Two pictures of the list in Chrome: choosing a device for the page, and the warning about the microphone permission">

*The picture shows made-up devices and a made-up site.*

## Use

- Click the button and choose a device. **Same as Windows** goes back to the normal device.
- The list shows the devices that are connected and ticked in SoundPicker, with the names and icons used there: headphones, speaker, or TV and screen. If an icon is wrong, correct the type in SoundPicker's settings.
- The choice lasts until you reload or leave the page. Tick **Always on ...** to use it on that site every time. Chrome then asks for lasting access to that one site.

## The microphone permission

Chrome lets a site switch its sound device only while the site may use the microphone. So the extension gives the site that permission, switches, and takes it back at once. This usually takes less than a second, and about a second when a Bluetooth device wakes up. It happens again when a new video starts on that page.

**In that moment, the site could turn on the microphone.** The extension explains this and asks before the first switch on each site. Without your consent it never gives the permission.

## Install

1. Open `chrome://extensions` and switch on **Developer mode**.
2. Click **Load unpacked** and choose the folder `extension`.
3. For the SoundPicker list, build the helper with `dotnet build Helper -c Release`, then start `ChromeSoundPickerHelper.exe` once from `Helper\bin\Release\net10.0-windows`. Do this again if the folder is moved.

Without the helper, all devices are listed.

## Good to know

- It works for normal video and audio players. Sites that create their sound in another way (Web Audio, such as many games) and players embedded from another site are not switched.
- It works only on secure sites (`https`).

## Technical details

| File | Purpose |
|---|---|
| `extension/background.js` | Permission, device search, remembered sites |
| `extension/page.js` | Switches the players in the page |
| `extension/popup.html`, `popup.css`, `popup.js` | The list and the warning |
| `Helper` | Tells the extension what SoundPicker shows. Uses SoundPicker's own source files from the folder above and only reads its settings |

The helper is registered for the current user in `HKCU\Software\Google\Chrome\NativeMessagingHosts\chromesoundpicker.helper`. Only this extension may start it. Nothing is sent over the internet.
