/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Speech choices named for each system (2026).
*/
using System;

namespace TDV
{
	/// <summary>
	/// The "Speak with" choices in Options > Speech, named for the system the game runs on:
	/// there is no Microsoft SAPI on a Mac, and only the Mac has a VoiceOver choice.
	/// </summary>
	public static class SpeechChoices
	{
		public struct Choice
		{
			public string name;
			public SapiSpeech.SpeechSource source;

			public Choice(string name, SapiSpeech.SpeechSource source)
			{
				this.name = name;
				this.source = source;
			}
		}

		public enum Platform
		{
			windows,
			mac,
			linux
		}

		public static Platform current
		{
			get
			{
				if (OperatingSystem.IsWindows())
					return Platform.windows;
				return OperatingSystem.IsMacOS() ? Platform.mac : Platform.linux;
			}
		}

		public static Choice[] forThisComputer()
		{
			return forPlatform(current);
		}

		public static Choice[] forPlatform(Platform p)
		{
			switch (p) {
				case Platform.mac:
					return new Choice[] {
						new Choice("VoiceOver", SapiSpeech.SpeechSource.screenReader),
						new Choice("Auto detect: VoiceOver when it's on, otherwise the system voice", SapiSpeech.SpeechSource.auto),
						new Choice("System voice", SapiSpeech.SpeechSource.SAPI),
						new Choice("VoiceOver announcements, the older way, which can be cut off", SapiSpeech.SpeechSource.announcements)
					};
				case Platform.linux:
					return new Choice[] {
						new Choice("System voice, through Speech Dispatcher", SapiSpeech.SpeechSource.SAPI),
						new Choice("Auto detect: Orca's speech settings", SapiSpeech.SpeechSource.auto)
					};
				default:
					return new Choice[] {
						new Choice("Microsoft SAPI", SapiSpeech.SpeechSource.SAPI),
						new Choice("Auto detect: JAWS or NVDA when running, otherwise Microsoft SAPI", SapiSpeech.SpeechSource.auto)
					};
			}
		}

		/// <summary>
		/// The name of a choice on this computer. Mac-only choices read in a settings file copied to another system are auto detect there.
		/// </summary>
		public static string nameOf(SapiSpeech.SpeechSource source)
		{
			return nameOf(source, current);
		}

		public static string nameOf(SapiSpeech.SpeechSource source, Platform p)
		{
			Choice[] choices = forPlatform(p);
			foreach (Choice c in choices) {
				if (c.source == source)
					return c.name;
			}
			return source == SapiSpeech.SpeechSource.SAPI ? choices[0].name : "Auto detect";
		}

		/// <summary>
		/// A speed (-10 to 10) as spoken: "normal speed", "3 faster" or "5 slower".
		/// </summary>
		public static string rateName(int rate)
		{
			if (rate == 0)
				return "normal speed";
			return Math.Abs(rate) + (rate > 0 ? " faster" : " slower");
		}
	}
}
