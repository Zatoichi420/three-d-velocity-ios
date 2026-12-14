/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Platform layer added for the cross-platform port (2026).
*/
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace BPCSharedComponent.Platform.Sdl
{
	/// <summary>
	/// Speech on macOS.
	///
	/// Screen reader speech (the "VoiceOver" and "Auto detect" choices) is spoken by Apple's speech synthesizer
	/// (AVSpeechSynthesizer) set to use VoiceOver's own voice and speed. It used to go to VoiceOver as accessibility
	/// announcements, but VoiceOver cuts an announcement off as soon as the next one arrives, and it can't say when
	/// it has finished, so a long jet description or message of the day was cut in half by the menu item after it.
	/// The synthesizer queues what it is given and says when it is done, as NVDA does on Windows. The old
	/// announcements are still a choice ("VoiceOver announcements"), and are used if the synthesizer can't load.
	///
	/// The text-to-speech voice ("System voice") is the built-in "say" command, with the voice and speed chosen
	/// in the game's options, or the ones in System Settings > Accessibility > Spoken Content if none are chosen.
	/// When VoiceOver is off, "Auto detect" uses the system voice so the game is never silent.
	/// Linux uses LinuxSpeech instead; on other systems only the voice part of this class works, through spd-say.
	/// </summary>
	public sealed class MacSpeech : ISpeechBackend
	{
		private readonly object voiceLock = new object();
		private Process sayProcess;
		private readonly bool isMac = OperatingSystem.IsMacOS();

		public void InitializeScreenReaders()
		{
			if (isMac)
				VoiceOver.Load();
		}

		private enum Route
		{
			none,
			synthesizer,
			announcement,
			systemVoice
		}

		// Where the last screen reader speech went, so the game can be told whether it is still being spoken.
		private volatile Route lastRoute = Route.none;
		private volatile string voiceName;
		private volatile int voiceRate;

		public ScreenReaderOutput ScreenReaderOutput { get; set; }

		public bool SpeakThroughScreenReader(string text, bool interrupt)
		{
			if (isMac) {
				bool voiceOverOn = VoiceOver.IsRunning();
				bool wantScreenReader = ScreenReaderOutput == ScreenReaderOutput.ScreenReader || voiceOverOn;
				if (wantScreenReader && ScreenReaderOutput != ScreenReaderOutput.Announcements) {
					if (interrupt)
						StopVoice();
					if (AppleSynthesizer.Speak(text, interrupt)) {
						lastRoute = Route.synthesizer;
						return true;
					}
				}
				if (voiceOverOn) {
					VoiceOver.Announce(text, interrupt);
					lastRoute = Route.announcement;
					return true;
				}
			}
			if (interrupt)
				StopVoice();
			SpeakWithVoice(text);
			lastRoute = Route.systemVoice;
			return true;
		}

		public bool? IsScreenReaderSpeaking
		{
			get
			{
				switch (lastRoute) {
					case Route.synthesizer:
						return AppleSynthesizer.IsSpeaking;
					case Route.systemVoice:
						return IsVoiceSpeaking;
					case Route.announcement:
						return null; // VoiceOver can't say; the game estimates it.
					default:
						return false;
				}
			}
		}

		public void StopScreenReader()
		{
			// VoiceOver has no "stop" for announcements; a new high-priority announcement replaces the old one.
			// The synthesizer and the fallback voice are stopped here.
			AppleSynthesizer.Stop();
			StopVoice();
		}

		public string[] ListVoices()
		{
			if (!isMac)
				return VoiceLists.ParseSpdVoices(VoiceLists.Run("spd-say", "-L"));
			return VoiceLists.ParseSayVoices(VoiceLists.Run("/usr/bin/say", "-v", "?"));
		}

		public void SetVoiceOptions(string voiceName, int rate)
		{
			this.voiceName = string.IsNullOrEmpty(voiceName) ? null : voiceName;
			voiceRate = rate;
		}

		/// <summary>
		/// The arguments for "say" (or "spd-say" off the Mac) before the text: the chosen voice and speed, if any.
		/// </summary>
		public static string[] VoiceArguments(bool mac, string voice, int rate)
		{
			var args = new System.Collections.Generic.List<string>();
			if (!mac)
				args.Add("--wait");
			if (!string.IsNullOrEmpty(voice)) {
				args.Add(mac ? "-v" : "-y");
				args.Add(voice);
			}
			if (rate != 0) {
				args.Add("-r");
				args.Add((mac ? VoiceLists.SayWordsPerMinute(rate) : VoiceLists.SpdRate(rate)).ToString(System.Globalization.CultureInfo.InvariantCulture));
			}
			// "--" so text starting with a dash is not read as an option.
			args.Add("--");
			return args.ToArray();
		}

		public void SpeakWithVoice(string text)
		{
			lock (voiceLock) {
				stopVoiceLocked();
				try {
					ProcessStartInfo info = new ProcessStartInfo(isMac ? "/usr/bin/say" : "spd-say");
					foreach (string a in VoiceArguments(isMac, voiceName, voiceRate))
						info.ArgumentList.Add(a);
					info.ArgumentList.Add(text);
					info.UseShellExecute = false;
					info.CreateNoWindow = true;
					info.RedirectStandardOutput = true;
					info.RedirectStandardError = true;
					sayProcess = Process.Start(info);
				} catch (Exception e) {
					Trace.WriteLine("Could not start the system voice: " + e.Message);
					sayProcess = null;
				}
			}
		}

		public bool IsVoiceSpeaking
		{
			get
			{
				lock (voiceLock) {
					try {
						return sayProcess != null && !sayProcess.HasExited;
					} catch (InvalidOperationException) {
						return false;
					}
				}
			}
		}

		public void StopVoice()
		{
			lock (voiceLock)
				stopVoiceLocked();
		}

		private void stopVoiceLocked()
		{
			if (sayProcess == null)
				return;
			try {
				if (!sayProcess.HasExited) {
					sayProcess.Kill();
					sayProcess.WaitForExit(500);
				}
			} catch (Exception) {
				// It finished on its own.
			}
			sayProcess.Dispose();
			sayProcess = null;
		}

		// VoiceOver does not take over the keyboard the way JAWS does, so there is nothing to switch.
		public void EnableScreenReaderKeys()
		{
		}

		public void DisableScreenReaderKeys()
		{
		}

		/// <summary>
		/// Apple's speech synthesizer (AVSpeechSynthesizer in AVFoundation, macOS 11 and later), set with
		/// prefersAssistiveTechnologySettings so it speaks with VoiceOver's voice and speed. Unlike a VoiceOver
		/// announcement it queues what it's given, can be stopped, and says whether it is still speaking.
		/// Called through the Objective-C runtime, from whichever game thread speaks, one call at a time.
		/// </summary>
		private static unsafe class AppleSynthesizer
		{
			private const string objc = "/usr/lib/libobjc.A.dylib";
			private const string avFoundationPath = "/System/Library/Frameworks/AVFoundation.framework/AVFoundation";
			private const long AVSpeechBoundaryImmediate = 0;

			[DllImport(objc)] private static extern IntPtr objc_getClass(string name);
			[DllImport(objc)] private static extern IntPtr sel_registerName(string name);
			[DllImport(objc)] private static extern IntPtr objc_autoreleasePoolPush();
			[DllImport(objc)] private static extern void objc_autoreleasePoolPop(IntPtr pool);
			[DllImport(objc, EntryPoint = "objc_msgSend")] private static extern IntPtr send(IntPtr receiver, IntPtr selector);
			[DllImport(objc, EntryPoint = "objc_msgSend")] private static extern byte sendBool(IntPtr receiver, IntPtr selector);
			[DllImport(objc, EntryPoint = "objc_msgSend")] private static extern IntPtr sendPtr(IntPtr receiver, IntPtr selector, IntPtr arg);
			[DllImport(objc, EntryPoint = "objc_msgSend")] private static extern byte sendBoolPtr(IntPtr receiver, IntPtr selector, IntPtr arg);
			[DllImport(objc, EntryPoint = "objc_msgSend")] private static extern IntPtr sendByte(IntPtr receiver, IntPtr selector, byte arg);
			[DllImport(objc, EntryPoint = "objc_msgSend")] private static extern byte sendLong(IntPtr receiver, IntPtr selector, long arg);

			private static readonly object sync = new object();
			private static bool loaded, failed;
			private static IntPtr synthesizer;
			private static bool canUseVoiceOverSettings;

			private static bool load()
			{
				if (loaded)
					return true;
				if (failed)
					return false;
				try {
					NativeLibrary.Load(avFoundationPath);
					IntPtr synthClass = objc_getClass("AVSpeechSynthesizer");
					IntPtr utteranceClass = objc_getClass("AVSpeechUtterance");
					if (synthClass == IntPtr.Zero || utteranceClass == IntPtr.Zero)
						throw new InvalidOperationException("AVSpeechSynthesizer is missing");
					IntPtr pool = objc_autoreleasePoolPush();
					try {
						synthesizer = send(send(synthClass, sel_registerName("alloc")), sel_registerName("init"));
						if (synthesizer == IntPtr.Zero)
							throw new InvalidOperationException("AVSpeechSynthesizer could not be made");
						IntPtr probe = sendPtr(utteranceClass, sel_registerName("speechUtteranceWithString:"), nsString("x"));
						canUseVoiceOverSettings = probe != IntPtr.Zero
							&& sendBoolPtr(probe, sel_registerName("respondsToSelector:"), sel_registerName("setPrefersAssistiveTechnologySettings:")) != 0;
					} finally {
						objc_autoreleasePoolPop(pool);
					}
					if (!canUseVoiceOverSettings)
						Trace.WriteLine("This macOS can't give the speech synthesizer VoiceOver's settings (needs macOS 11).");
					loaded = true;
					return true;
				} catch (Exception e) {
					failed = true;
					Trace.WriteLine("The speech synthesizer could not be loaded, so VoiceOver announcements are used: " + e.Message);
					return false;
				}
			}

			/// <summary>
			/// Queues text, after stopping what is being said if interrupt is true. False if the synthesizer isn't available.
			/// </summary>
			public static bool Speak(string text, bool interrupt)
			{
				lock (sync) {
					if (!load())
						return false;
					IntPtr pool = objc_autoreleasePoolPush();
					try {
						if (interrupt)
							sendLong(synthesizer, sel_registerName("stopSpeakingAtBoundary:"), AVSpeechBoundaryImmediate);
						IntPtr utterance = sendPtr(objc_getClass("AVSpeechUtterance"), sel_registerName("speechUtteranceWithString:"), nsString(text));
						if (utterance == IntPtr.Zero)
							return false;
						if (canUseVoiceOverSettings)
							sendByte(utterance, sel_registerName("setPrefersAssistiveTechnologySettings:"), 1);
						sendPtr(synthesizer, sel_registerName("speakUtterance:"), utterance);
						return true;
					} catch (Exception e) {
						Trace.WriteLine("The speech synthesizer failed: " + e.Message);
						return false;
					} finally {
						objc_autoreleasePoolPop(pool);
					}
				}
			}

			public static bool IsSpeaking
			{
				get
				{
					lock (sync) {
						if (!loaded)
							return false;
						return sendBool(synthesizer, sel_registerName("isSpeaking")) != 0;
					}
				}
			}

			public static void Stop()
			{
				lock (sync) {
					if (!loaded)
						return;
					sendLong(synthesizer, sel_registerName("stopSpeakingAtBoundary:"), AVSpeechBoundaryImmediate);
				}
			}

			private static IntPtr nsString(string s)
			{
				byte[] utf8 = SDL.Utf8(s);
				fixed (byte* p = utf8)
					return sendPtr(objc_getClass("NSString"), sel_registerName("stringWithUTF8String:"), (IntPtr)p);
			}
		}

		/// <summary>
		/// Talks to VoiceOver through the Objective-C runtime: [[NSWorkspace sharedWorkspace] isVoiceOverEnabled]
		/// to see if it is on, and NSAccessibilityPostNotificationWithUserInfo with
		/// NSAccessibilityAnnouncementRequestedNotification to have it say something.
		/// AppKit calls are made on the main thread, where SDL runs its event loop.
		/// </summary>
		private static unsafe class VoiceOver
		{
			private const string objc = "/usr/lib/libobjc.A.dylib";
			private const string appKitPath = "/System/Library/Frameworks/AppKit.framework/AppKit";
			private const long NSAccessibilityPriorityMedium = 50;
			private const long NSAccessibilityPriorityHigh = 90;

			[DllImport(objc)] private static extern IntPtr objc_getClass(string name);
			[DllImport(objc)] private static extern IntPtr sel_registerName(string name);
			[DllImport(objc)] private static extern IntPtr objc_autoreleasePoolPush();
			[DllImport(objc)] private static extern void objc_autoreleasePoolPop(IntPtr pool);
			[DllImport(objc, EntryPoint = "objc_msgSend")] private static extern IntPtr send(IntPtr receiver, IntPtr selector);
			[DllImport(objc, EntryPoint = "objc_msgSend")] private static extern byte sendBool(IntPtr receiver, IntPtr selector);
			[DllImport(objc, EntryPoint = "objc_msgSend")] private static extern IntPtr sendPtr(IntPtr receiver, IntPtr selector, IntPtr arg);
			[DllImport(objc, EntryPoint = "objc_msgSend")] private static extern IntPtr sendLong(IntPtr receiver, IntPtr selector, long arg);
			[DllImport(objc, EntryPoint = "objc_msgSend")] private static extern IntPtr sendPtrPtr(IntPtr receiver, IntPtr selector, IntPtr a, IntPtr b);
			[DllImport(objc, EntryPoint = "objc_msgSend")] private static extern IntPtr sendPtrPtrLong(IntPtr receiver, IntPtr selector, IntPtr a, IntPtr b, long count);

			private static bool loaded;
			private static bool failed;
			private static delegate* unmanaged<IntPtr, IntPtr, IntPtr, void> postNotification;
			private static IntPtr announcementNotification, announcementKey, priorityKey;
			private static readonly ConcurrentQueue<(string text, bool interrupt)> pending = new ConcurrentQueue<(string, bool)>();
			private static volatile bool running;
			private static long lastCheck;

			public static void Load()
			{
				if (loaded || failed)
					return;
				try {
					IntPtr appKit = NativeLibrary.Load(appKitPath);
					postNotification = (delegate* unmanaged<IntPtr, IntPtr, IntPtr, void>)NativeLibrary.GetExport(appKit, "NSAccessibilityPostNotificationWithUserInfo");
					announcementNotification = *(IntPtr*)NativeLibrary.GetExport(appKit, "NSAccessibilityAnnouncementRequestedNotification");
					announcementKey = *(IntPtr*)NativeLibrary.GetExport(appKit, "NSAccessibilityAnnouncementKey");
					priorityKey = *(IntPtr*)NativeLibrary.GetExport(appKit, "NSAccessibilityPriorityKey");
					loaded = true;
					running = checkRunning();
					lastCheck = Environment.TickCount64;
				} catch (Exception e) {
					failed = true;
					Trace.WriteLine("VoiceOver support could not be loaded: " + e.Message);
				}
			}

			/// <summary>
			/// Whether VoiceOver is on. Checked at most once a second, since it can be switched with Command-F5 while playing.
			/// </summary>
			public static bool IsRunning()
			{
				Load();
				if (!loaded)
					return false;
				long now = Environment.TickCount64;
				if (now - lastCheck > 1000) {
					lastCheck = now;
					running = checkRunning();
				}
				return running;
			}

			private static bool checkRunning()
			{
				IntPtr pool = objc_autoreleasePoolPush();
				try {
					IntPtr workspace = send(objc_getClass("NSWorkspace"), sel_registerName("sharedWorkspace"));
					return workspace != IntPtr.Zero && sendBool(workspace, sel_registerName("isVoiceOverEnabled")) != 0;
				} finally {
					objc_autoreleasePoolPop(pool);
				}
			}

			public static void Announce(string text, bool interrupt)
			{
				pending.Enqueue((text, interrupt));
				if (SDL.SDL_IsMainThread() != 0)
					drainQueue();
				else
					SDL.SDL_RunOnMainThread(&drain, IntPtr.Zero, 0);
			}

			[UnmanagedCallersOnly]
			private static void drain(IntPtr unused)
			{
				drainQueue();
			}

			private static void drainQueue()
			{
				while (pending.TryDequeue(out var item)) {
					try {
						post(item.text, item.interrupt);
					} catch (Exception e) {
						Trace.WriteLine("VoiceOver announcement failed: " + e.Message);
					}
				}
			}

			private static void post(string text, bool interrupt)
			{
				IntPtr pool = objc_autoreleasePoolPush();
				try {
					IntPtr nsText = nsString(text);
					IntPtr priority = sendLong(objc_getClass("NSNumber"), sel_registerName("numberWithLong:"),
						interrupt ? NSAccessibilityPriorityHigh : NSAccessibilityPriorityMedium);
					IntPtr* keys = stackalloc IntPtr[2] { announcementKey, priorityKey };
					IntPtr* values = stackalloc IntPtr[2] { nsText, priority };
					IntPtr info = sendPtrPtrLong(objc_getClass("NSDictionary"), sel_registerName("dictionaryWithObjects:forKeys:count:"),
						(IntPtr)values, (IntPtr)keys, 2);
					IntPtr app = send(objc_getClass("NSApplication"), sel_registerName("sharedApplication"));
					IntPtr element = send(app, sel_registerName("mainWindow"));
					if (element == IntPtr.Zero)
						element = app;
					postNotification(element, announcementNotification, info);
				} finally {
					objc_autoreleasePoolPop(pool);
				}
			}

			private static IntPtr nsString(string s)
			{
				byte[] utf8 = SDL.Utf8(s);
				fixed (byte* p = utf8)
					return sendPtr(objc_getClass("NSString"), sel_registerName("stringWithUTF8String:"), (IntPtr)p);
			}
		}
	}
}
