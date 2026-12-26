// The signs for the kinds of devices, the same as in SoundPicker's menu, from the icon font of Windows. Shared by the list and
// the button in the toolbar. Anything unknown counts as a speaker, as there.
const SIGNS = { Headphones: "\uE7F6", Screen: "\uE7F4", Speaker: "\uE7F5" };
const signOf = device => SIGNS[device.kind] ?? SIGNS.Speaker;
