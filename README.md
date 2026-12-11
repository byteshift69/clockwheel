BYTESHiFT Clockwheel Format Playlist Generator

<img width="886" height="653" alt="image" src="https://github.com/user-attachments/assets/4b82b266-5770-49b5-a143-88d8c0c73873" />

This is a 'Clockwheel' format playlist generator, for radio station use. Input is a group of playlists in .m3u format, from which a format is defined. The generator loops through each playlist in the format, selecting a track from each in turn and adding it to the master playlist, until the desired number of tracks is reached. It attempts to avoid repeating the same artist during the interval that you specify. You can select the character encoding of the output playlist, and there is also the option of stopping the generation on the boundary of your format, so that the resulting playlist loops cleanly.

This is written in C# using the .NET 8 runtime. Claude assisted in the creation of this code.
If you would like to listen to a station powered by this generator, please visit https://brazi.net
Build instructions and binaries coming soon.
