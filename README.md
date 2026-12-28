# DataPuppy

**See which apps are eating your data, what it costs you, and switch them off.**

My laptop used 500 MB of my data without asking me. Data is expensive in South Africa, so I wanted to know where it went. Now you can check yours.

![DataPuppy showing apps, their data use and cost](docs/screenshot.png)

*Screenshot from demo mode, with made-up numbers.*

> **This is a beta.** It changes Windows Firewall rules. If anything stops working, use **Menu > Undo all my switches**.

## What it does

- **Names the culprits.** Every app and Windows service, live and as totals for today, 7 days and 30 days. No more mystery `svchost.exe`.
- **Switches internet off per app**, and remembers your choice.
- **Shows the cost in rand.** Type in your bundle price and see what each app cost you.
- **Shows the real price of your data.** Mark what you didn't want, and see what the data you did want really cost per GB.
- **Warns you** when an app gets greedy, or when something that's switched off still uses data.
- **Closes apps completely**, including the ones that keep running after you close the window.

## Get it

1. Download `DataPuppy.exe` from the [latest release](https://github.com/etherealdude/DataPuppy/releases).
2. Double-click it and approve the administrator prompt.

It's one small file with nothing to install. You need 64-bit Windows 10 or 11 with .NET Framework 4.8, which up-to-date Windows already has.

Windows may warn you about an unknown publisher, because the app isn't signed yet. The full source is here if you'd rather check it or build it yourself.

**Why administrator?** Windows requires it to see each app's traffic and to change firewall rules.

## Your privacy

Your usage stays on your computer, in `C:\ProgramData\Wilderness Digital\DataPuppy`. DataPuppy sends nothing anywhere. It sees how much data an app uses, not what's in it. It only opens a web page if you click a link.

## Good to know

- It counts from when you start it. It can't see what was used before that.
- Totals run a little lower than your provider's, because packet overhead isn't counted.
- Traffic inside your home network isn't counted. Through a VPN, traffic can show twice.
- **Microsoft Edge WebView2** is used by other apps, such as Teams and possibly WhatsApp. Switching it off can stop them working.
- Switching off **Background Intelligent Transfer Service** also stops that Windows service. While it's off, some updates won't download, including security fixes. Switch it on now and then.
- The electricity figure is an estimate: 0.15 kWh per GB, the [2023 average for mobile networks](https://www.gsma.com/get-involved/gsma-foundry/wp-content/uploads/2024/12/131224-True-North-Green-Network.pdf) (GSMA). Networks have other costs too.

## Removing it

Do these in order, or your blocks will stay behind:

1. **Menu > Undo all my switches**
2. If **Start with Windows** is ticked, untick it
3. **Menu > Exit**
4. Delete `DataPuppy.exe`, plus the `Wilderness Digital\DataPuppy` folders in `C:\ProgramData` and `C:\Program Files`

## Build it

Double-click `build.cmd`, which uses the compiler already in Windows, or open `DataPuppy.csproj` in Visual Studio. To look around without touching your firewall, run `DataPuppy.exe --demo`.

## Found a problem?

Please [open an issue](https://github.com/etherealdude/DataPuppy/issues) with a screenshot and your Windows version. Check that nothing private is showing first.

---

Made in South Africa by [Wilderness Digital](https://www.facebook.com/WildernessDigital). The name "Wilderness Digital" and its logo are not covered by the code's licence.
