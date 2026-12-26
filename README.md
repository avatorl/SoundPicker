# Sound Picker

Switch your speakers, headphones and microphone on Windows with two clicks: click the icon near the clock, then click the device you want.

Paired Bluetooth devices are always in the list, even when they are not connected. Click one, and Sound Picker connects it and moves the sound to it as soon as it is available.

![The Sound Picker menu: speakers and headphones, then microphones, each with a volume slider](images/menu.png)

*All pictures on this page show made-up devices. Most show dark mode; there is a [light mode](#light-or-dark) too.*

It is free, open source and lightweight: it only works when you click something or when Windows reports a change. It sends nothing over the internet.

If a device is too quiet, or you want more bass or clearer voices, there is an optional [amplifier and equalizer](#amplifier-and-equalizer).

## Install

1. Download `SoundPicker-….zip` from the [latest release](../../releases/latest). If you don't want the amplifier and equalizer, you can take the file with `without-amplifier` in its name instead.
2. Open the ZIP and drag everything in it, `SoundPicker.exe` and the folders `engine` and `ChromeSoundPicker`, to a folder where it can stay, for example `Documents\Apps`.
3. Double-click `SoundPicker.exe`. There is no installer, nothing else is needed, and you don't need administrator rights, except for the [amplifier](#amplifier-and-equalizer) if you want to use it.

Windows may show "Windows protected your PC", because the file is not signed with a paid certificate. If you downloaded it from this page, click **More info**, then **Run anyway**. You can also [build it yourself](#technical-details).

It is made for Windows 11 on an ordinary (x64) PC.

**To update**, click the icon, choose **Exit**, and replace the files with the new ones. Your settings are kept. If you use the [add-on for Chrome](#add-on-for-chrome), also click its reload arrow in `chrome://extensions`. **To remove it**, untick **Start with Windows** and all boxes under **Amplifier** in **Settings**, exit, and delete the files.

## How to use it

1. Start Sound Picker. A coloured icon appears near the clock. If you don't see it, click the small **^** arrow there and drag the icon out next to the clock.
2. Click the icon. The devices in use are highlighted, with a coloured bar on the left and a green status on the right; for the microphone, that is a green circle. The symbol in each line shows the kind of device.
3. Click a device to use it. It is used for everything: general sound, music and calls.

The list updates by itself while it is open, so you can see devices connect and disconnect.

You can also use the keyboard while the menu is open: press the number shown in front of a device. Speakers and headphones always have **1** to **5**, and microphones **6** to **9**. Any others have no number, so click them instead.

**Alt** and the same number switches the device in any program, without opening the menu. **Alt+~** (the key to the left of the 1) turns the sound off and on. Sound Picker then takes these key combinations away from other programs, such as Excel. You can turn this off in **Settings**.

![The menu while a Bluetooth device is being connected](images/menu-connecting.png)

When you pick a Bluetooth device that is not connected:

- The icon turns yellow while Sound Picker tries to connect, for about a minute.
- If the device doesn't answer, the icon turns red. Sound Picker stops trying but keeps waiting. Whenever the device connects, the sound moves to it.
- To retry, click the device again. To stop waiting, click a different device.

Sound Picker never shows notifications. If something needs your attention, such as Bluetooth being off, the top line of the menu says so.

Choosing headphones doesn't change your microphone, and the other way round.

### The same sound on two devices

To hear the same sound on two devices, for example on two headsets, choose the first one as usual. Then open the menu again, hold **Ctrl** and click the second one. It is highlighted too and gets the note "also in use", and the icon near the clock shows a **2**. The menu stays open, so that you can see this; press Esc or click elsewhere to close it. **Ctrl**+click the device again to stop, or another one to use that instead. A normal click on any speaker or headphones also stops it.

![The menu while two devices play the same sound, with a general slider and one for each device](images/menu-two.png)

- The second device is a little late, usually about a tenth of a second. With two headsets nobody notices, but two speakers in one room sound like an echo.
- Each of the two devices then has its own volume slider below its name. The slider at the top, the volume keys and the mute key change both and keep the difference between them. If you use the normal Windows volume steps, the keys change only the first device.
- Two Bluetooth devices share one radio, so the sound may drop out if it is weak or busy.
- Films from some streaming services may stay silent on the second device.
- If the second device disconnects, it is used again when it comes back. After you exit Sound Picker, only the first device is used.

## The icon

![The icon's looks: in use, speaker, two devices, low volume, sound off, microphone off, connecting, no answer, no device](images/icons.png)

The shape shows the kind of device: headphones, loudspeaker, or screen. A **2** means that [two devices](#the-same-sound-on-two-devices) play the same sound. The colour shows its status:

| Colour | Meaning |
| --- | --- |
| Green | The device is in use. The lower the volume, the paler the green |
| Yellow | Connecting to the device you chose, or waiting for you to plug it in or turn on Bluetooth, or for headphones that disconnected to come back |
| Red | The device didn't answer. It will still be used if it connects later |
| Grey, without a symbol | There is no sound device |

A line across the icon means that the sound is off. A red ring around it means that the microphone is off. This is the microphone's setting in Windows; muting yourself inside a meeting app doesn't change it.

## Volume

Each section of the menu has a volume slider for the device in use: one for sound, one for the microphone. Drag it, or point at it and turn the mouse wheel. Click the symbol on the left to mute or unmute.

When you choose a speaker or headphones, the sound is turned on and the volume is set to 75% for headphones or 25% for speakers and TVs, even if that device was already in use. You can change both numbers in the **Settings** window. Microphone volume is never changed by switching.

### Larger volume steps

This is off at first. To turn it on, tick **Volume keys and headphone buttons in larger steps** in **Settings**.

The volume keys on your keyboard then move in larger steps than usual: 0, 10, 20, 30 and so on to 100%. The mute key turns the sound off and on. For these keys and **Alt+~**, a bar near the bottom of the main screen shows the device's icon and the volume, and disappears by itself. At 0 the icon is crossed out and the bar says "off".

To get the normal Windows steps of 2 back, untick the option. The normal steps also return when you exit Sound Picker. The Windows volume slider is not affected.

The volume buttons on Bluetooth headphones use the same steps, and the bar replaces the Windows volume popup. This works with headphones that share their volume with Windows. Some headphones keep it to themselves; then Windows and Sound Picker don't notice the buttons. The headphone buttons were tested with a couple of headphone models only, so they may behave differently with yours.

### Microphone off and on

When the microphone in use is turned off or on, for example with the microphone key on your keyboard, a microphone icon appears in the same place as the volume bar. When the microphone is off, the icon is crossed out and has a red ring. It also appears when another program switches the microphone in Windows. On Lenovo laptops it replaces Lenovo's own small popup, which is also hidden when you choose another microphone; this was tested on one ThinkPad.

This is on at first only on Lenovo laptops that have that popup. Elsewhere, tick **Show an icon on the screen when the microphone is turned off or on** in **Settings** to use it. If your laptop shows a microphone popup of its own, you will then see both, because Sound Picker can hide only Lenovo's. Muting yourself inside a meeting app usually doesn't change the microphone in Windows, so no icon appears then.

### Bluetooth speakers that are always at full volume

Some Bluetooth speakers ignore the volume that Windows sends them: they are silent at 0% and equally loud at any other level. To fix that, open **Settings…** and tick the box in the speaker's line, in the **Volume on PC** column. The slider, the volume keys and the Windows volume then work as usual.

- Set the knob on the speaker to the loudest level you want. The PC can only go below it.
- Only the devices you tick are affected. Others, such as your headphones, work as before.
- It works only while Sound Picker is running. After you exit, programs stay at the level they had last, because Windows remembers it.
- To stop using Sound Picker, first untick the box, and let the programs you use play something. That gives them their full volume back.
- If you tick a device that doesn't have this problem, it becomes too quiet. Untick it to undo that.

## Amplifier and equalizer

If a device is too quiet even at 100%, or you want more bass or clearer voices, Sound Picker can change that. Open **Settings…** and tick the box in the device's line, in the **Amplifier** column. Windows asks for administrator rights, and then all sound stops for a few seconds. Some programs have to be told to play again afterwards. Sound Picker restarts itself too.

Two more lines then appear in the menu whenever that device is in use:

![The menu with the amplifier buttons Off, +3, +6 and +10 dB, and the equalizer below the devices](images/menu-amplifier.png)

- **Amplifier** makes everything louder: click +3, +6 or +10 dB, or Off. +10 dB sounds about twice as loud. The volume slider still goes from 0 to 100%. The menu stays open, so that you can compare the steps.
- **Equalizer…** opens a window with ten sliders, from low tones on the left to high tones on the right. Double-click one to set it to 0.

![The equalizer window with ten sliders](images/equalizer.png)

Each device has its own settings. They apply at once, without administrator rights. In the menu, connected devices that have the amplifier show "Am" and "Eq" on the right. When the amplifier is on, "Am" also shows the level, such as "Am +6 dB". On the devices in use, "Am" and "Eq" are green when they are on. The equalizer is on when any of its sliders is not at 0.

- Be careful with your ears: turn the volume down before you choose a higher step.
- The amplifier is meant for quiet sound. Sound that is already loud can become distorted; then choose a lower step. Raising sliders in the equalizer can do the same.
- The settings stay in effect after you exit Sound Picker.
- To remove the amplifier from a device, untick it. When you untick the last one, everything that was installed is removed again, except for your settings. Do this before you delete Sound Picker.
- The device must be connected when you tick it, because Sound Picker checks whether the amplifier works with it. If it doesn't, Sound Picker says so and puts everything back. The check can take up to half a minute.
- An update of a sound driver can switch it off. The box is then no longer ticked; tick it again.
- While it is installed, Windows accepts sound effects that Microsoft hasn't approved, because this one isn't. Some copy-protected films or music may then refuse to play. See [Technical details](#technical-details).
- Keep the folder `engine` next to `SoundPicker.exe`. Without it, the **Amplifier** column doesn't appear, and everything else works as usual.

## Stay silent when headphones disconnect

When Bluetooth headphones disconnect, for example because the battery is empty, Windows moves the sound to another device, such as your speakers. To keep the PC silent instead, tick **Stay silent when Bluetooth headphones or speakers disconnect** in **Settings**. This is off at first.

Sound Picker then mutes the device that Windows picked, and the icon turns yellow while it waits. When the headphones connect again, the sound goes back to them, and a few seconds later the other device is no longer muted. To use another device in the meantime, choose it in the menu.

- You may hear a very short sound from the other device, because Sound Picker can only react after Windows has switched.
- Switching the headphones off yourself has the same effect as an empty battery.
- Music or videos may keep playing without sound. Microphones are not affected.

## Choose which devices you see

Click **Settings…** in the menu. A window lists all your wired, built-in and paired Bluetooth sound devices, including those not available now. Tick the ones you want in the menu. Symbols show the type of each device and whether it is connected: a green tick means that it can be used now. Point at a line to see the same in words.

![The settings window with a tick box for each device, and below them the start volumes and options](images/settings.png)

Headphones are blue, speakers are green, microphones are brown, and everything else, such as a TV, is grey. TVs and other screens are not ticked at first. Tick one if you want to use its sound.

To rename a device, right-click it in this window, choose **Rename**, type the name and press Enter. Windows and other programs show the new name too, usually followed by the model in brackets. All parts of a Bluetooth device, such as its microphone, get the same name. **Use the original name** in the same menu shows that name and undoes it. If you pair a Bluetooth device again, or plug a USB device into another port, you may have to rename it again.

Some devices describe themselves wrongly, such as a speaker that claims to be headphones. Right-click the device in this window to correct its type, and the icon will follow.

## Options

The lower part of the **Settings** window lets you:

- start Sound Picker with Windows
- turn the Alt key shortcuts on or off
- choose between larger steps and the normal Windows steps for the volume keys and headphone buttons
- show an icon on the screen when the microphone is turned off or on
- keep the PC silent when Bluetooth headphones or speakers disconnect
- choose between [light and dark](#light-or-dark), or the same as Windows
- see the version, and click it to open this page

At the bottom of the menu, **Windows sound settings** opens that page in Windows, and **Exit** closes Sound Picker.

Starting `SoundPicker.exe` again while it is running opens the menu, so you can also use a shortcut or a hotkey.

## Light or dark

At first, Sound Picker is light or dark like your taskbar. To change that, choose **Light** or **Dark** in **Settings**. It applies at once to the menu, the volume bar and the settings window. The accent colour is the one that you chose in Windows.

![The same menu in light and in dark](images/light-and-dark.png)

The menu is slightly see-through, like frosted glass, and in dark mode the settings and equalizer windows are too. This needs Windows 11 version 22H2 or later, with transparency effects switched on in **Settings > Personalization > Colors** in Windows. Otherwise they are solid. Windows may also make them solid to save the battery.

**Same as Windows** follows the **Windows mode** in that same place, not the app mode. If you change it while the settings window of Sound Picker is open, close that window and open it again.

## Add-on for Chrome

With the optional extension [ChromeSoundPicker](ChromeSoundPicker/README.md), the sound of a single web page can play on a different device than everything else. It offers the devices you ticked in Sound Picker, with the same names and symbols.

<img src="images/chrome-add-on.png" width="760" alt="Two pictures of the list in Chrome: choosing a device for the page, and the warning about the microphone permission">

Before the first switch on a site, it explains that Chrome needs a short microphone permission for this, and asks whether you want to continue.

It comes with the Sound Picker download, in the folder `ChromeSoundPicker`. It is not in the Chrome Web Store, so you load it from that folder. Chrome calls this an "unpacked" extension:

1. Keep the folder `ChromeSoundPicker` next to `SoundPicker.exe`, and start Sound Picker once. That connects it to Chrome.
2. In Chrome, open `chrome://extensions` and switch on **Developer mode** at the top right.
3. Click **Load unpacked** and choose the folder `ChromeSoundPicker`.
4. Reload the pages that were already open.

[More about the add-on](ChromeSoundPicker/README.md), such as how to always use a certain device on a site. If you don't want it, you can delete the folder.

## Good to know

- Pair a new Bluetooth device once in Windows settings. After that it appears in the list.
- A Bluetooth headset's microphone makes its sound worse while in use. This is a Bluetooth limitation. For the best sound, choose a different microphone.
- An unplugged wired device appears in the menu only if you tick it. If you click it, Sound Picker waits until it is plugged in.
- The device in use is always in the menu, even if you unticked it.
- Some programs, such as meeting apps, have their own sound settings and may ignore the Windows default.
- The settings and a log with the names of your sound devices stay on your PC. If you share the log when reporting a problem, remove any names you don't want others to see.

## Technical details

Written in C# with Windows Forms on .NET 10, with no third-party packages.

To build it yourself, install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and run this in the project folder. The program appears in the `app` folder. Exit Sound Picker first if it runs from there.

```powershell
dotnet publish -c Release -o app
```

This small version needs the .NET 10 Desktop Runtime on the PC. The file in the releases has it built in, which makes it larger:

```powershell
dotnet publish -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o release
```

| File | Purpose |
| --- | --- |
| `Program.cs` | Starts the program and allows only one running copy |
| `TrayApp.cs` | Tray icon, menu, and waiting for Bluetooth devices |
| `AudioDevices.cs` | Lists devices, switches the default, requests connections |
| `DeviceNames.cs` | Renames devices |
| `HotKeys.cs` | Alt+1 to Alt+9 and Alt+~ in all programs |
| `DeviceWatcher.cs` | Receives Windows' reports about device changes |
| `DevicesWindow.cs` | Settings window: which devices to show, their volume when chosen, the choice of light or dark, and the options |
| `DeviceVolume.cs` | Reads, changes and follows a device's volume |
| `SoundCopy.cs` | Plays the same sound on a second device |
| `PcVolume.cs` | Lowers the sound on the PC for Bluetooth speakers that ignore the volume |
| `PairVolume.cs` | The general volume while two devices play |
| `AmplifierSetup.cs` | Installs and removes the engine of the amplifier, and switches it on or off for a device |
| `EqualizerApo.cs` | Amplifier and equalizer: writes the settings of the engine |
| `GainPicker.cs` | The amplifier buttons in the menu |
| `EqualizerWindow.cs` | The window with the equalizer sliders |
| `VolumeSlider.cs` | Volume sliders in the menu |
| `VolumeKeys.cs` | Larger steps for the volume keys |
| `HeadphoneSteps.cs` | The same steps for the buttons on Bluetooth headphones |
| `VolumePopup.cs` | Hides the Windows volume popup when headphone buttons are used, and the Lenovo microphone popup |
| `SilentDrop.cs` | Keeps the PC silent when a Bluetooth device disconnects |
| `VolumeBar.cs` | The volume and microphone bar on the screen |
| `AppInfo.cs` | Version number and link to this page |
| `CoreAudio.cs` | Definitions of the Windows sound interfaces |
| `MenuLook.cs` | Tray icons, and the appearance of the menu: colours, device symbols, transparency and glass |
| `Settings.cs` | Saved choices, starting with Windows, log file |
| `ChromeAddOn.cs` | Tells the add-on for Chrome which devices to show |
| `ChromeSoundPicker` | The [add-on for Chrome](#add-on-for-chrome) |

- **Connecting** uses the documented driver request [`KSPROPERTY_ONESHOT_RECONNECT`](https://learn.microsoft.com/windows-hardware/drivers/audio/ksproperty-oneshot-reconnect).
- **Switching and renaming** use `IPolicyConfig`, an interface Microsoft doesn't document. Windows has no official alternative, so a future Windows update could break it.
- **Headphone buttons** are recognised by an undocumented mark that Windows puts on volume changes from Bluetooth devices. The Windows volume popup is found by its window type and size, because Windows has no official way to hide it. A Windows update could break either; volume keys would still work.
- **The Lenovo microphone popup** belongs to Lenovo's hotkey software, which also handles the key itself. Sound Picker reacts to the microphone being muted in Windows, and finds the popup by its window type. A Lenovo update could make the popup visible again.
- **The second device** gets a digital copy of what plays on the first one, through [WASAPI loopback](https://learn.microsoft.com/windows/win32/coreaudio/loopback-recording). No microphone is used, and nothing is stored.
- **The amplifier and equalizer** use the unmodified engine of [Equalizer APO](https://sourceforge.net/projects/equalizerapo/) 1.4.2, which runs inside the sound service of Windows. It is copied to `C:\Program Files\SoundPicker Engine`, registered as a sound effect (APO), and added to the effects of each device you tick. Effects that the device already had are kept, and put back when you untick it. Because the engine isn't signed for this, the Windows setting `DisableProtectedAudioDG` is switched on until it is removed. If Equalizer APO itself is installed, Sound Picker uses that one and leaves it in place.
- **The blur of the see-through menu** is drawn by Windows itself ([`DWMWA_SYSTEMBACKDROP_TYPE`](https://learn.microsoft.com/windows/win32/api/dwmapi/ne-dwmapi-dwmwindowattribute)), only while the menu is open. The settings and equalizer windows use `SetWindowCompositionAttribute` instead, which Microsoft doesn't document; if a Windows update breaks it, switch off transparency effects in Windows or choose **Light**.
- **Settings** are in `%APPDATA%\SoundPicker\settings.json`.
- **The log** is in `%LOCALAPPDATA%\SoundPicker\log.txt`.

## License

[MIT](LICENSE), except for the folder `engine`. That is separate software: the engine of Equalizer APO by Jonas Thedering, under the [GNU GPL version 2](engine/License.txt), with the libraries it needs. `engine/README.txt` tells where its source code is; it is also attached to the [releases](../../releases).
