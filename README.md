## BYTESHiFT Clockwheel Format Playlist Generator

<img width="886" height="653" alt="image" src="https://github.com/user-attachments/assets/e5342390-a0ed-4d09-accf-436fe4aedad5" />

This is a 'Clockwheel' format playlist generator, for radio station use. Input is a group of playlists in .m3u format, from which a format (template) is defined. The generator loops through each playlist in the template, selecting a track from each playlist in turn and adding it to the master playlist, until the desired number of tracks is reached. It attempts to avoid repeating the same artist during the interval that you specify. You can select the character encoding of the output playlist, and there is also the option of stopping the generation on the boundary of your format, so that the resulting playlist loops cleanly.

This is written in C# using the .NET 8 runtime. Claude assisted in the creation of this code.
If you would like to listen to a station powered by this generator, please visit https://brazi.net

To build on Windows:
 1. Download the .NET 8 SDK installer for your platform from https://dotnet.microsoft.com/en-us/download/dotnet/8.0 and install
 2. Clone or download this repo's files into the directory of your choice
 3. Open a Powershell window into the directory you chose above
 4. Execute `dotnet run` to directly compile and run
 5. To build a standalone executable (large), execute: `dotnet publish -c Release -r win-x64 --self-contained -p:PublishSingleFile=true`, Substituting your architecture for 'win-x64' if necessary. The compiled executable can be found underneath your directory in `bin\Release\net8.0-windows\win-x64\publish' (again substituting your architecture for 'win-x64')
