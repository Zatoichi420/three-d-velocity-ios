/* This source is provided under the GNU AGPLv3 license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Original game copyright (C) Munawar Bijani.
* iOS and iPadOS speech backend added 2026: the speech service for ISpeechBackend, using
* AVSpeechSynthesizer and VoiceOver announcements.
*/
using System;
using System.Linq;
using AVFoundation;
using BPCSharedComponent.Platform;
using CoreFoundation;
using UIKit;

namespace TDV.iOS
{
	/// <summary>
	/// Speaks for the game on iPhone and iPad. The game's own text goes to Apple's speech synthesizer
	/// (so it keeps working with VoiceOver on or off); with the output set to Announcements and VoiceOver
	/// running, it goes to VoiceOver instead, in the user's own VoiceOver voice.
	/// </summary>
	public sealed class IosSpeech : ISpeechBackend
	{
		private readonly object gate = new object();
		private AVSpeechSynthesizer synthesizer;
		private string voiceId;
		private int rate;
		private volatile bool lastWasAnnouncement;

		public ScreenReaderOutput ScreenReaderOutput { get; set; }

		public void InitializeScreenReaders()
		{
			lock (gate) {
				if (synthesizer == null)
					synthesizer = new AVSpeechSynthesizer();
			}
		}

		public bool SpeakThroughScreenReader(string text, bool interrupt)
		{
			if (string.IsNullOrWhiteSpace(text))
				return true;
			bool announce = ScreenReaderOutput == ScreenReaderOutput.Announcements && UIAccessibility.IsVoiceOverRunning;
			if (announce) {
				lastWasAnnouncement = true;
				DispatchQueue.MainQueue.DispatchAsync(() => UIAccessibility.PostNotification(UIAccessibilityPostNotification.Announcement, new Foundation.NSString(text)));
				return true;
			}
			lastWasAnnouncement = false;
			Say(text, interrupt);
			return true;
		}

		public void StopScreenReader()
		{
			StopVoice();
		}

		public bool? IsScreenReaderSpeaking
		{
			get { return lastWasAnnouncement ? (bool?)null : IsVoiceSpeaking; }
		}

		public void SpeakWithVoice(string text)
		{
			if (!string.IsNullOrWhiteSpace(text))
				Say(text, true);
		}

		public bool IsVoiceSpeaking
		{
			get
			{
				lock (gate)
					return synthesizer != null && synthesizer.Speaking;
			}
		}

		public void StopVoice()
		{
			lock (gate) {
				if (synthesizer != null)
					synthesizer.StopSpeaking(AVSpeechBoundary.Immediate);
			}
		}

		public string[] ListVoices()
		{
			return ListEngineVoices().Select(v => v.SpokenName).ToArray();
		}

		public void SetVoiceOptions(string voice, int rate)
		{
			var match = ListEngineVoices().FirstOrDefault(v => v.SpokenName == voice || v.Name == voice);
			SetEngineVoice(match.Id, rate);
		}

		public bool UsesEngineVoice
		{
			get { return ScreenReaderOutput != ScreenReaderOutput.Announcements; }
		}

		public EngineVoice[] ListEngineVoices()
		{
			return AVSpeechSynthesisVoice.GetSpeechVoices()
				.Select(v => new EngineVoice(v.Identifier, v.Name, v.Language))
				.OrderBy(v => v.Name, StringComparer.OrdinalIgnoreCase)
				.ToArray();
		}

		public void SetEngineVoice(string id, int rate)
		{
			lock (gate) {
				voiceId = string.IsNullOrEmpty(id) ? null : id;
				this.rate = rate;
			}
		}

		// VoiceOver on iOS does not take over the keyboard, so there is nothing to switch.
		public void EnableScreenReaderKeys()
		{
		}

		public void DisableScreenReaderKeys()
		{
		}

		private void Say(string text, bool interrupt)
		{
			lock (gate) {
				if (synthesizer == null)
					synthesizer = new AVSpeechSynthesizer();
				if (interrupt)
					synthesizer.StopSpeaking(AVSpeechBoundary.Immediate);
				using (var utterance = new AVSpeechUtterance(text)) {
					if (voiceId != null) {
						var voice = AVSpeechSynthesisVoice.FromIdentifier(voiceId);
						if (voice != null)
							utterance.Voice = voice;
					}
					// The game's rate runs from about -10 (slow) to 10 (fast), 0 being normal.
					float r = AVSpeechUtterance.DefaultSpeechRate + rate * 0.03f;
					utterance.Rate = Math.Max(AVSpeechUtterance.MinimumSpeechRate, Math.Min(AVSpeechUtterance.MaximumSpeechRate, r));
					synthesizer.SpeakUtterance(utterance);
				}
			}
		}
	}
}
