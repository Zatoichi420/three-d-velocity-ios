/* This source is provided under the GNU AGPLv3 license; see the LICENSE file in the repository root.
* Original game copyright (C) Munawar Bijani. iOS and iPadOS port added 2026.
*/
using System;
using System.Collections.Generic;
using System.Threading;
using BPCSharedComponent.ExtendedAudio;
using BPCSharedComponent.Input;
using CoreFoundation;
using UIKit;

namespace TDV
{
	/// <summary>
	/// The game's window services on iPhone and iPad. There is no drawn window: the game talks and plays
	/// sound. Text entry is an alert with a text field. First version: chat rooms list their messages by
	/// speech only (the Mac's chat panel with its Tab areas comes later).
	/// </summary>
	public sealed class IosGameWindow : IGameWindow
	{
		private readonly object chatLock = new object();
		private readonly List<String> history = new List<String>();
		private volatile bool canceled;
		private volatile bool inChat;

		public static void Run()
		{
			new IosGameWindow().start();
		}

		private void start()
		{
			Common.gameHasFocus = true;
			Common.mainGUI = this;
			Common.guiHandle = IntPtr.Zero;
			DSound.initialize(Addendums.File.commonAppPath);
			Common.applySavedVolumes();
			DXInput.DInputInit(IntPtr.Zero);
			new Thread(GameFlow.startGame).Start();
		}

		public String receiveInput(String defaultText, bool password)
		{
			return receiveInput(defaultText, password, null);
		}

		public String receiveInput(String defaultText, bool password, String label)
		{
			string result = "";
			canceled = false;
			using (var done = new ManualResetEventSlim(false)) {
				DispatchQueue.MainQueue.DispatchAsync(() => {
					string title = string.IsNullOrEmpty(label) ? "Edit text" : label;
					UIAlertController alert = UIAlertController.Create(title, null, UIAlertControllerStyle.Alert);
					alert.AddTextField(field => {
						field.Text = defaultText ?? "";
						field.SecureTextEntry = password;
						field.AccessibilityLabel = title;
					});
					alert.AddAction(UIAlertAction.Create("OK", UIAlertActionStyle.Default, _ => {
						result = alert.TextFields[0].Text ?? "";
						done.Set();
					}));
					alert.AddAction(UIAlertAction.Create("Cancel", UIAlertActionStyle.Cancel, _ => {
						canceled = true;
						done.Set();
					}));
					TDV.iOS.IosScreen.Present(alert);
				});
				done.Wait();
			}
			return result;
		}

		public bool inputCanceled { get { return canceled; } }

		public String receiveInput()
		{
			return receiveInput("", false);
		}

		public void startWaitCursor()
		{
		}

		public void stopWaitCursor()
		{
		}

		public void startChat(String caption)
		{
			lock (chatLock)
				history.Clear();
			inChat = true;
			say(caption);
		}

		public void leaveChat()
		{
			inChat = false;
			Common.repop();
		}

		public void addToHistory(String message)
		{
			if (!inChat)
				return;
			lock (chatLock)
				history.Add(message);
			say(message);
		}

		public void copyMessage()
		{
			string text = Client.getCurrentMessage();
			DispatchQueue.MainQueue.DispatchAsync(() => UIPasteboard.General.String = text ?? "");
		}

		public void commit(ChatRoomMember[] members)
		{
		}

		public void add(ChatRoomMember member)
		{
		}

		public void remove(ChatRoomMember member)
		{
		}

		private static void say(String text)
		{
			if (String.IsNullOrEmpty(text))
				return;
			SapiSpeech.purge();
			SapiSpeech.speak(text);
		}
	}
}
