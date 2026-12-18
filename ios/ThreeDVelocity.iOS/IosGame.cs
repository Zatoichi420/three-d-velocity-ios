/* This source is provided under the GNU AGPLv3 license; see the LICENSE file in the repository root.
* Original game copyright (C) Munawar Bijani. iOS and iPadOS port added 2026.
*/
using System;
using System.Threading;

namespace TDV.iOS
{
	/// <summary>Starts the game when the app opens.</summary>
	public static class IosGame
	{
		public static void Start()
		{
			if (!IosPlatform.UseGameFolder()) {
				// The sounds (the "s" folder) are packaged into the app from the Three-D-Velocity-Binaries repository.
				Console.WriteLine("TDV the game's sounds are not in this build, so the game cannot start.");
				var speech = new IosSpeech();
				speech.InitializeScreenReaders();
				speech.SpeakThroughScreenReader("Three-D Velocity cannot start, because the game's sounds are not in this build.", true);
				return;
			}
			var thread = new Thread(() => Common.Main(new string[0]));
			thread.Name = "Three-D Velocity";
			thread.Start();
		}
	}
}
