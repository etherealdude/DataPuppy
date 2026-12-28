DataPuppy - Wilderness Digital
==============================
Shows which apps and Windows services use your internet data, and switches them on or off.

RUN      Double-click DataPuppy.exe and approve the administrator prompt.
         Closing the window leaves it watching by the clock. Right-click that icon to exit.
BUILD    Double-click build.cmd (needs nothing installed), or open DataPuppy.csproj in Visual Studio.
LOOK     DataPuppy.exe --demo shows made-up numbers and never touches the firewall.

Good to know
- It counts from the moment it runs. It can't see what was used before that.
- Totals run a little under your provider's figure: packet overhead isn't counted.
- Traffic through a VPN can show twice: once for the app and once for the VPN program.
- Switches are Windows Firewall rules in the group "DataPuppy". They stay in force after you exit.
  Menu > "Undo all my switches" removes every one.
- Menu > "What does my data cost?" shows, per app, what you paid and an estimate of the electricity it took
  to deliver it: 0.15 kWh per GB, the 2023 average for mobile networks (GSMA). Networks have other costs too.
- Switching off "Background Intelligent Transfer Service" also stops that Windows service, because a firewall
  rule alone can miss it. Switch it on again, or use "Undo all my switches", BEFORE deleting DataPuppy.
- If something that is OFF still uses data, DataPuppy says so in red.
- "Close all" closes every running copy of an app, also the ones without a window. It asks first, and asks again
  before forcing anything that still has a window open. Windows services and parts of Windows don't get the button.
- Click "wanted" on a row to mark it "unwanted". With your bundle price filled in, DataPuppy then shows the real
  price per GB of the data you did want: what you paid in total, divided by the wanted GB. Everything counts as
  wanted until you say otherwise.
- DataPuppy remembers what you switched off. If something else removes the firewall rule, it puts it back and
  tells you. This only happens while DataPuppy is running.
- "always on" entries are needed to get online at all.
- "Start with Windows" copies the exe to Program Files\Wilderness Digital\DataPuppy. After a rebuild,
  exit DataPuppy, run the new exe, then turn that option off and on to refresh the copy.
- Usage is saved in ProgramData\Wilderness Digital\DataPuppy\usage.tsv. Nothing is sent anywhere.

Files
  NetTrace.cs    listens to Windows' network events (ETW)     Firewall.cs   the on/off rules
  Apps.cs        process id to app or service name            UsageStore.cs daily totals
  Brand.cs       colours, backdrop, icon                         AppList.cs    the list
  MainForm.cs    window, tray, alerts                         Autostart.cs  start with Windows
  Logo.png       the logo in the header                       AboutForm.cs  the About window
  Cost.cs        rand and electricity sums
  ServiceHold.cs stops and restores the BITS service
  Closer.cs      finds and closes running apps
