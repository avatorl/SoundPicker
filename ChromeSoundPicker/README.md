# ChromeSoundPicker

An optional add-on to [Sound Picker](../README.md). It is a small Chrome extension: choose the speakers or headphones for the video and audio on one page, while everything else on the PC keeps playing where it was.

<img src="../images/chrome-add-on.png" width="760" alt="Two pictures of the list in Chrome: choosing a device for the page, and the warning about the microphone permission">

*The picture shows made-up devices and a made-up site.*

## Use

- Click the button and choose a device. **Same as Windows** goes back to the normal device.
- The list shows the devices that are connected and ticked in SoundPicker, with the names and icons used there: headphones, speaker, or TV and screen. If an icon is wrong, correct the type in SoundPicker's settings.
- The choice lasts until you reload or leave the page, unless you tick **Always use ...**.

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

The extension is not in the Chrome Web Store. You install it from a folder on your PC, which Chrome calls an "unpacked" extension.

1. On the [main page of Sound Picker](https://github.com/avatorl/SoundPicker), click **Code**, then **Download ZIP**. Unpack it to a folder where it can stay, because Chrome uses the files there.
2. In Chrome, open `chrome://extensions` and switch on **Developer mode** at the top right.
3. Click **Load unpacked** and choose the folder `ChromeSoundPicker\extension`.
4. To keep its button visible, click the puzzle piece at the top right of Chrome, then the pin next to **ChromeSoundPicker**.
5. Reload the pages that were already open.

It works now, and lists all your sound devices.

### Show the devices from Sound Picker

To see only the devices you ticked in Sound Picker, with the names and icons used there, the extension needs a small helper program. Chrome doesn't let extensions read other programs' settings. You build the helper once:

1. Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).
2. In the folder `ChromeSoundPicker`, run `dotnet build Helper -c Release`.
3. Start `ChromeSoundPickerHelper.exe` once. It is in `Helper\bin\Release\net10.0-windows`. It registers itself with Chrome and says when it is done.

If you move the folder later, do step 3 again, and load the extension from the new place.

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
