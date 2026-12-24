# Sound Picker

Switch your speakers, headphones and microphone on Windows with two clicks: click the icon near the clock, then click the device you want.

Paired Bluetooth devices are always in the list, even when they are not connected. Click one, and Sound Picker connects it and moves the sound to it as soon as it is available.

![The Sound Picker menu: speakers and headphones, then microphones, each with a volume slider](images/menu.png)

*All pictures on this page show made-up devices.*

It is free, open source and lightweight: it only works when you click something or when Windows reports a change. It sends nothing over the internet.

## Install

1. Download the ZIP file from the [latest release](../../releases/latest).
2. Open the ZIP and drag `SoundPicker.exe` to a folder where it can stay, for example `Documents\Apps`.
3. Double-click it. There is no installer, nothing else is needed, and you don't need administrator rights.

Windows may show "Windows protected your PC", because the file is not signed with a paid certificate. If you downloaded it from this page, click **More info**, then **Run anyway**. You can also [build it yourself](#technical-details).

It is made for Windows 11 on an ordinary (x64) PC.

**To update**, click the icon, choose **Options**, then **Exit**, and replace the file with the new one. Your settings are kept. **To remove it**, untick **Start with Windows** under **Options**, exit, and delete the file.

## How to use it

1. Start Sound Picker. A coloured icon appears near the clock. If you don't see it, click the small **^** arrow there and drag the icon out next to the clock.
2. Click the icon. The devices in use have a tick.
3. Click a device to use it. It is used for everything: general sound, music and calls.

The list updates by itself while it is open, so you can see devices connect and disconnect.

You can also use the keyboard while the menu is open: press the number shown in front of a device. The numbers run through the whole list: with 4 speakers and 3 microphones, the microphones are **5** to **7**. With more than nine devices, speakers and headphones get **1** to **5** and microphones **6** to **9**; any others have no number, so click them instead.

**Alt** and the same number switches the device in any program, without opening the menu. **Alt+~** (the key to the left of the 1) turns the sound off and on. Sound Picker then takes these key combinations away from other programs, such as Excel. You can turn this off under **Options**.

![The menu while a Bluetooth device is being connected](images/menu-connecting.png)

When you pick a Bluetooth device that is not connected:

- The icon turns yellow while Sound Picker tries to connect, for about a minute.
- If the device doesn't answer, the icon turns red. Sound Picker stops trying but keeps waiting. Whenever the device connects, the sound moves to it.
- To retry, click the device again. To stop waiting, click a different device.

Sound Picker never shows notifications. If something needs your attention, such as Bluetooth being off, the top line of the menu says so.

Choosing headphones doesn't change your microphone, and the other way round.

## The icon

![The icon's looks: in use, speaker, low volume, sound off, microphone off, connecting, no answer, no device](images/icons.png)

The shape shows the kind of device: headphones, loudspeaker, or screen. The colour shows its status:

| Colour | Meaning |
| --- | --- |
| Green | The device is in use. The lower the volume, the paler the green |
| Yellow | Connecting to the device you chose, or waiting for you to plug it in or turn on Bluetooth, or for headphones that disconnected to come back |
| Red | The device didn't answer. It will still be used if it connects later |
| Grey, without a symbol | There is no sound device |

A line across the icon means that the sound is off. A red ring around it means that the microphone is off. This is the microphone's setting in Windows; muting yourself inside a meeting app doesn't change it.

## Volume

Each section of the menu has a volume slider for the device in use: one for sound, one for the microphone. Drag it, or point at it and turn the mouse wheel. Click the symbol on the left to mute or unmute.

When you choose a speaker or headphones, the sound is turned on and the volume is set to 75% for headphones or 25% for speakers and TVs, even if that device was already in use. You can change both numbers at the bottom of the **Settings** window. Microphone volume is never changed by switching.

### Larger volume steps

This is off at first. To turn it on, tick **Volume keys and headphone buttons in larger steps** under **Options**.

The volume keys on your keyboard then move in larger steps than usual: 0, 10, 20, 30 and so on to 100%. The mute key turns the sound off and on. For these keys and **Alt+~**, a bar near the bottom of the main screen shows the device's icon and the volume, and disappears by itself. At 0 the icon is crossed out and the bar says "off".

To get the normal Windows steps of 2 back, untick the option. The normal steps also return when you exit Sound Picker. The Windows volume slider is not affected.

The volume buttons on Bluetooth headphones use the same steps, and the bar replaces the Windows volume popup. This works with headphones that share their volume with Windows. Some headphones keep it to themselves; then Windows and Sound Picker don't notice the buttons. The headphone buttons were tested with a couple of headphone models only, so they may behave differently with yours.

## Stay silent when headphones disconnect

When Bluetooth headphones disconnect, for example because the battery is empty, Windows moves the sound to another device, such as your speakers. To keep the PC silent instead, tick **Stay silent when Bluetooth headphones or speakers disconnect** under **Options**. This is off at first.

Sound Picker then mutes the device that Windows picked, and the icon turns yellow while it waits. When the headphones connect again, the sound goes back to them, and a few seconds later the other device is no longer muted. To use another device in the meantime, choose it in the menu.

- You may hear a very short sound from the other device, because Sound Picker can only react after Windows has switched.
- Switching the headphones off yourself has the same effect as an empty battery.
- Music or videos may keep playing without sound. Microphones are not affected.

## Choose which devices you see

Click **Settings…** in the menu. A window lists all your wired, built-in and paired Bluetooth sound devices, including those not available now. Tick the ones you want in the menu.

![The settings window with a tick box for each device, and the start volumes at the bottom](images/settings.png)

Headphones are blue, speakers are green, microphones are brown, and everything else, such as a TV, is grey. TVs and other screens are not ticked at first. Tick one if you want to use its sound.

Some devices describe themselves wrongly, such as a speaker that claims to be headphones. Right-click the device in this window to correct its type, and the icon will follow.

## Options

The **Options** line at the bottom of the menu lets you:

- start Sound Picker with Windows
- turn the Alt key shortcuts on or off
- choose between larger steps and the normal Windows steps for the volume keys and headphone buttons
- keep the PC silent when Bluetooth headphones or speakers disconnect
- open the Windows sound settings
- see the version, and click it to open this page
- exit

Starting `SoundPicker.exe` again while it is running opens the menu, so you can also use a shortcut or a hotkey.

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
| `HotKeys.cs` | Alt+1 to Alt+9 and Alt+~ in all programs |
| `DeviceWatcher.cs` | Receives Windows' reports about device changes |
| `DevicesWindow.cs` | Settings window: which devices to show, and their volume when chosen |
| `DeviceVolume.cs` | Reads, changes and follows a device's volume |
| `VolumeSlider.cs` | Volume sliders in the menu |
| `VolumeKeys.cs` | Larger steps for the volume keys |
| `HeadphoneSteps.cs` | The same steps for the buttons on Bluetooth headphones |
| `VolumePopup.cs` | Hides the Windows volume popup when headphone buttons are used |
| `SilentDrop.cs` | Keeps the PC silent when a Bluetooth device disconnects |
| `VolumeBar.cs` | The volume bar on the screen |
| `AppInfo.cs` | Version number and link to this page |
| `CoreAudio.cs` | Definitions of the Windows sound interfaces |
| `MenuLook.cs` | Tray icons, and light and dark menu appearance |
| `Settings.cs` | Saved choices, starting with Windows, log file |

- **Connecting** uses the documented driver request [`KSPROPERTY_ONESHOT_RECONNECT`](https://learn.microsoft.com/windows-hardware/drivers/audio/ksproperty-oneshot-reconnect).
- **Switching** uses `IPolicyConfig`, an interface Microsoft doesn't document. Windows has no official alternative, so a future Windows update could break it.
- **Headphone buttons** are recognised by an undocumented mark that Windows puts on volume changes from Bluetooth devices. The Windows volume popup is found by its window type and size, because Windows has no official way to hide it. A Windows update could break either; volume keys would still work.
- **Settings** are in `%APPDATA%\SoundPicker\settings.json`.
- **The log** is in `%LOCALAPPDATA%\SoundPicker\log.txt`.

## License

[MIT](LICENSE)
