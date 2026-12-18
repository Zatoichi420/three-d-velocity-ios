/* This source is provided under the GNU AGPLv3 license; see the LICENSE file in the repository root.
* Original game copyright (C) Munawar Bijani. iOS and iPadOS port added 2026.
*/
using System;
using System.IO;
using BPCSharedComponent.Platform;
using CoreFoundation;
using Foundation;
using UIKit;

namespace TDV.iOS
{
	/// <summary>
	/// Puts the iOS services in place for the game: sound, controllers and keys, speech and message boxes,
	/// and tells the game where its data and sounds are.
	/// </summary>
	public static class IosPlatform
	{
		/// <summary>The keyboard and controller service, kept so touch gestures can press virtual keys.</summary>
		public static IosInputBackend Input { get; private set; }

		/// <summary>The input service, made now if the screen needs it before the game has started.</summary>
		public static IosInputBackend InputOrNew()
		{
			if (Input == null)
				Input = new IosInputBackend();
			return Input;
		}

		/// <summary>
		/// Where the game keeps its settings and saved data (the app's own folder, which the app can write to),
		/// as a TDV_DATA_DIR value. Call before the game reads any path.
		/// </summary>
		public static void UseAppDataFolder()
		{
			if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("TDV_DATA_DIR")))
				return;
			string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Three-D Velocity", "data");
			Directory.CreateDirectory(dir);
			Environment.SetEnvironmentVariable("TDV_DATA_DIR", dir);
		}

		/// <summary>
		/// The game loads its sounds, maps and tracks relative to the working directory. Returns true if the
		/// app carries them (the "s" folder), after pointing the working directory there.
		/// </summary>
		public static bool UseGameFolder()
		{
			string[] candidates = { NSBundle.MainBundle.ResourcePath, NSBundle.MainBundle.BundlePath, AppContext.BaseDirectory };
			foreach (string dir in candidates) {
				if (!string.IsNullOrEmpty(dir) && Directory.Exists(Path.Combine(dir, "s"))) {
					Directory.SetCurrentDirectory(dir);
					return true;
				}
			}
			return false;
		}

		public static void Install(AudioSettings audioSettings)
		{
			IosSpeech speech = new IosSpeech();
			speech.InitializeScreenReaders();
			PlatformServices.Input = InputOrNew();
			PlatformServices.Audio = IosAudio.Create(audioSettings != null && audioSettings.Headphone3D);
			PlatformServices.Speech = speech;
			if (audioSettings != null) {
				speech.SetVoiceOptions(audioSettings.SpeechVoice, audioSettings.SpeechRate);
				speech.SetEngineVoice(audioSettings.AppleVoice, audioSettings.SpeechRate);
			}
			PlatformServices.Desktop = new IosDesktop();
		}
	}

	/// <summary>Message boxes and quitting, as alerts that VoiceOver reads.</summary>
	public sealed class IosDesktop : IDesktop
	{
		public void ShowMessage(string text, string caption, MessageKind kind)
		{
			using (var done = new System.Threading.ManualResetEventSlim(false)) {
				DispatchQueue.MainQueue.DispatchAsync(() => {
					UIAlertController alert = UIAlertController.Create(caption, text, UIAlertControllerStyle.Alert);
					alert.AddAction(UIAlertAction.Create("OK", UIAlertActionStyle.Default, _ => done.Set()));
					IosScreen.Present(alert);
				});
				done.Wait();
			}
		}

		public bool AskYesNo(string text, string caption)
		{
			bool yes = false;
			using (var done = new System.Threading.ManualResetEventSlim(false)) {
				DispatchQueue.MainQueue.DispatchAsync(() => {
					UIAlertController alert = UIAlertController.Create(caption, text, UIAlertControllerStyle.Alert);
					alert.AddAction(UIAlertAction.Create("Yes", UIAlertActionStyle.Default, _ => { yes = true; done.Set(); }));
					alert.AddAction(UIAlertAction.Create("No", UIAlertActionStyle.Cancel, _ => done.Set()));
					IosScreen.Present(alert);
				});
				done.Wait();
			}
			return yes;
		}

		public void ProcessEvents()
		{
		}

		public void Exit()
		{
			// iOS apps do not close themselves; the game returns to its start and the person leaves with the home gesture.
		}
	}

	/// <summary>Finds the view controller that is showing, to present alerts from.</summary>
	public static class IosScreen
	{
		public static void Present(UIViewController controller)
		{
			UIViewController top = null;
			foreach (UIScene scene in UIApplication.SharedApplication.ConnectedScenes) {
				if (scene is UIWindowScene windowScene) {
					foreach (UIWindow window in windowScene.Windows)
						if (window.IsKeyWindow || top == null)
							top = window.RootViewController;
				}
			}
			while (top != null && top.PresentedViewController != null)
				top = top.PresentedViewController;
			if (top != null)
				top.PresentViewController(controller, true, null);
		}
	}
}
