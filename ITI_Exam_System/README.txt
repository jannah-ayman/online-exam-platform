ITI Examination System
======================

You need
- Windows 10 or 11, 64-bit
- ASP.NET Core Runtime 10, x64 (not the plain .NET Runtime; the SDK also works):
  https://dotnet.microsoft.com/download/dotnet/10.0
- SQL Server 2025. The free Express edition is enough. The backup was made on
  2025, so 2022 and older cannot restore it:
  https://www.microsoft.com/sql-server/sql-server-downloads
- SQL Server Management Studio (SSMS), to restore the backup

First time: restore the database
1. Copy online-examination-system.bak to a simple folder such as C:\ITI, so that
   SQL Server can read it.
2. In SSMS, right-click Databases, then Restore Database.
3. Choose Device, press ... , add the .bak file and press OK.
4. Keep the database name db87568 and press OK.
   If it complains about a file path, open the Files page, check
   "Relocate all files to folder", and try again.

Run
1. Extract the whole zip to a folder you can write to.
2. Double-click start.cmd

It checks that the database is there and opens http://localhost:5222
If the database is missing it says so and stops. It never creates one.
See ACCOUNTS.txt to sign in.

Options
  start.cmd -Server "PC\NAME"     another SQL Server
  start.cmd -Database "NAME"      the name you restored the database under
  start.cmd -Port 5300            another port
The server and database you choose are saved in config.json for later runs.

Good to know
- The site opens on this computer only, and works on the restored database:
  what you change is saved there, and the others do not see it.
- "Close expired attempts" on an exam gives grade 0 to everyone whose time
  is over and who did not submit.
- The administrator password is fixed in start.ps1. Change it before real use.

If something goes wrong
- "Windows protected your PC": More info, then Run anyway.
- "ASP.NET Core Runtime 10 (x64) is not installed": install it from the link above.
- "Port 5222 is already in use": start.cmd -Port 5300
