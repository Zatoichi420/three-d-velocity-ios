/* This source is provided under the GNU AGPLv3 license; see the LICENSE file in the repository root.
* Original game copyright (C) Munawar Bijani. iOS self-test added 2026.
*/
using System;
using BPCSharedComponent.Platform;
using BPCSharedComponent.Platform.Sdl;

namespace TDV.iOS
{
	/// <summary>
	/// A quick check of the iOS platform services, run when the app starts with TDV_SELFTEST=1.
	/// It writes "SELFTEST ..." lines to the console, so a build can be checked without anyone looking at it.
	/// </summary>
	public static class IosSelfTest
	{
		public static void Run()
		{
			try {
				var speech = new IosSpeech();
				speech.InitializeScreenReaders();
				Console.WriteLine("SELFTEST speech voices=" + speech.ListEngineVoices().Length);
				var input = new IosInputBackend();
				Console.WriteLine("SELFTEST input controllers=" + input.GetGameControllers().Count);
				input.SetVirtualKey(BPCSharedComponent.Input.Key.Space, true);
				Console.WriteLine("SELFTEST virtual key held=" + input.IsPressed(BPCSharedComponent.Input.Key.Space));
				var audio = (OpenAlBackend)IosAudio.Create(true);
				audio.Initialize();
				Console.WriteLine("SELFTEST audio open, hrtf=" + audio.HrtfActive + " name=" + audio.HrtfName);
				Console.WriteLine("SELFTEST PASS");
			} catch (Exception e) {
				Console.WriteLine("SELFTEST FAIL " + e.GetType().Name + ": " + e.Message);
			}
		}
	}
}
