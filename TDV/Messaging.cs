/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Changes (2026): New file. Private messages to anyone on the server, a reply key, your own messages kept in the
* F8/F9 history, muting players, and a player's stats from the player list.
*/
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace TDV
{
	/// <summary>
	/// Private messages and the things you can do with another player: message them, see their stats, mute them.
	/// W (and SHIFT+W to reply) work in the hangar and in games; the chat room windows use the same calls.
	/// Mutes are kept on this computer, by call sign, and silence that player's chat, private messages and voice.
	/// </summary>
	public static class Messaging
	{
		/// <summary>Someone on the server, from the player list.</summary>
		public sealed class OnlinePlayer
		{
			public String tag;
			public String name;
			public bool admin;
			/// <summary>Where they are ("in the hangar"), or empty if the server doesn't say.</summary>
			public String where = "";
		}

		/// <summary>What can be done with another player, in the order the menus list them.</summary>
		public enum PlayerAction
		{
			message,
			stats,
			mute
		}

		/// <summary>The server puts this between the sender's call sign and the text of a private message.</summary>
		public const String PrivateMarker = " (private): ";

		private static readonly object sync = new object();
		private static String lastFromName, lastFromTag;
		private static HashSet<String> muted;
		private static int backgroundBusy;

		private static String mutedFile
		{
			get { return Path.Combine(Addendums.File.appPath, "muted.txt"); }
		}

		/// <summary>Forgets who last messaged us, for a new online session.</summary>
		public static void reset()
		{
			lock (sync) {
				lastFromName = null;
				lastFromTag = null;
			}
		}

		/// <summary>
		/// Called for every incoming chat line. Returns false if it should be dropped because the sender is muted.
		/// A private message also becomes the one the reply key answers.
		/// </summary>
		public static bool accept(MessageType type, String text)
		{
			if (text == null)
				return true;
			if (type == MessageType.privateMessage) {
				String from = senderOfPrivate(text);
				if (from == null)
					return true;
				if (isMuted(from))
					return false;
				lock (sync) {
					if (!String.Equals(lastFromName, from, StringComparison.OrdinalIgnoreCase))
						lastFromTag = null; // The server finds them by call sign.
					lastFromName = from;
				}
				return true;
			}
			if (type == MessageType.normal) {
				String from = senderOfChat(text);
				if (from != null && isMuted(from))
					return false;
			}
			return true;
		}

		/// <summary>The call sign in "Name (private): text", or null.</summary>
		public static String senderOfPrivate(String text)
		{
			int i = text == null ? -1 : text.IndexOf(PrivateMarker, StringComparison.Ordinal);
			return i > 0 ? text.Substring(0, i) : null;
		}

		/// <summary>The call sign in a chat line "Name: text", or null.</summary>
		public static String senderOfChat(String text)
		{
			int i = text == null ? -1 : text.IndexOf(": ", StringComparison.Ordinal);
			return i > 0 ? text.Substring(0, i) : null;
		}

		/// <summary>Who the reply key answers, or null if nobody has messaged us yet.</summary>
		public static String lastSender
		{
			get { lock (sync) return lastFromName; }
		}

		public static String lastSenderTag
		{
			get { lock (sync) return lastFromTag; }
		}

		// ---- Muting ----

		private static HashSet<String> mutedSet()
		{
			if (muted != null)
				return muted;
			HashSet<String> set = new HashSet<String>(StringComparer.OrdinalIgnoreCase);
			try {
				if (File.Exists(mutedFile))
					foreach (String line in File.ReadAllLines(mutedFile))
						if (line.Trim().Length > 0)
							set.Add(line.Trim());
			}
			catch (Exception e) {
				System.Diagnostics.Trace.WriteLine("Couldn't read the muted players: " + e.Message);
			}
			muted = set;
			return muted;
		}

		public static bool isMuted(String callSign)
		{
			if (String.IsNullOrWhiteSpace(callSign))
				return false;
			lock (sync)
				return mutedSet().Contains(callSign.Trim());
		}

		/// <summary>Mutes or unmutes a player, saves the list and says which.</summary>
		public static void toggleMute(String callSign)
		{
			if (String.IsNullOrWhiteSpace(callSign))
				return;
			callSign = callSign.Trim();
			bool nowMuted;
			lock (sync) {
				HashSet<String> set = mutedSet();
				nowMuted = !set.Remove(callSign);
				if (nowMuted)
					set.Add(callSign);
				try {
					List<String> lines = new List<String>(set);
					lines.Sort(StringComparer.OrdinalIgnoreCase);
					File.WriteAllLines(mutedFile, lines);
				}
				catch (Exception e) {
					System.Diagnostics.Trace.WriteLine("Couldn't save the muted players: " + e.Message);
				}
			}
			SapiSpeech.speak(nowMuted
				? callSign + " is muted. You won't hear their chat, private messages or voice, on any server, until you unmute them."
				: callSign + " is unmuted.", SapiSpeech.SpeakFlag.interruptable);
		}

		// ---- The player list ----

		/// <summary>
		/// Everyone on the server, from the server. Waits for the server, so don't call it on the window's thread.
		/// </summary>
		/// <returns>The players, or null if the server didn't answer.</returns>
		public static List<OnlinePlayer> allPlayers()
		{
			BinaryReader r;
			bool full = Client.serverHasMessaging;
			if (!Client.tryGetResponse(CSCommon.buildCMDString(full ? CSCommon.cmd_listPlayers : CSCommon.cmd_whois), out r))
				return null;
			List<OnlinePlayer> list = new List<OnlinePlayer>();
			using (r) {
				int count = r.ReadInt16();
				for (int i = 0; i < count; i++) {
					OnlinePlayer p = new OnlinePlayer();
					p.tag = r.ReadString();
					p.name = r.ReadString();
					if (full) {
						p.admin = r.ReadBoolean();
						p.where = r.ReadString();
					} else if (p.name.EndsWith(" (GM)", StringComparison.Ordinal)) {
						// Older servers mark admins in the name.
						p.name = p.name.Substring(0, p.name.Length - 5);
						p.admin = true;
					}
					list.Add(p);
				}
			}
			list.Sort((a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.name, b.name));
			return list;
		}

		/// <summary>Everyone on the server except you. Null if the server didn't answer.</summary>
		public static List<OnlinePlayer> otherPlayers()
		{
			List<OnlinePlayer> all = allPlayers();
			if (all != null)
				all.RemoveAll(p => String.Equals(p.tag, Client.serverTag, StringComparison.Ordinal));
			return all;
		}

		/// <summary>"Name, admin, in the hangar, muted".</summary>
		public static String describe(OnlinePlayer p)
		{
			String text = p.name;
			if (p.admin)
				text += ", admin";
			if (!String.IsNullOrEmpty(p.where))
				text += ", " + p.where;
			if (isMuted(p.name))
				text += ", muted";
			return text;
		}

		/// <summary>The actions for another player: message, stats (if the server keeps them), mute.</summary>
		public static List<PlayerAction> actions()
		{
			List<PlayerAction> list = new List<PlayerAction>();
			list.Add(PlayerAction.message);
			if (Client.serverHasStats)
				list.Add(PlayerAction.stats);
			list.Add(PlayerAction.mute);
			return list;
		}

		public static String label(PlayerAction a, String callSign)
		{
			switch (a) {
				case PlayerAction.message:
					return "Send a private message";
				case PlayerAction.stats:
					return "View stats";
				default:
					return isMuted(callSign) ? "Unmute" : "Mute";
			}
		}

		public static String[] labels(List<PlayerAction> list, String callSign)
		{
			return list.ConvertAll(a => label(a, callSign)).ToArray();
		}

		// ---- The hangar and game menus (W, SHIFT+W) ----

		/// <summary>
		/// W: everyone else on the server, wherever they are. ENTER on a name offers a private message, their stats
		/// and muting them.
		/// </summary>
		public static void whoIs()
		{
			List<OnlinePlayer> others = otherPlayers();
			if (others == null)
				return;
			if (others.Count == 0) {
				SapiSpeech.speak("Nobody else is on the server right now.", SapiSpeech.SpeakFlag.interruptable);
				return;
			}
			String[] names = others.ConvertAll(describe).ToArray();
			int choice = Common.GenerateMenu("Players on the server. Press ENTER on a name to message them, see their stats or mute them.",
				names, Common.getIncDecVol());
			if (choice == -1)
				return;
			playerMenu(others[choice].tag, others[choice].name);
		}

		/// <summary>What to do with one player, as a menu.</summary>
		public static void playerMenu(String tag, String callSign)
		{
			List<PlayerAction> list = actions();
			int choice = Common.GenerateMenu(callSign, labels(list, callSign), Common.getIncDecVol());
			if (choice == -1 || Client.closed)
				return;
			switch (list[choice]) {
				case PlayerAction.message:
					askAndSend(tag, callSign, "Private message to " + callSign);
					break;
				case PlayerAction.stats:
					ServerMenus.showPlayerStats(callSign);
					break;
				default:
					toggleMute(callSign);
					break;
			}
		}

		/// <summary>SHIFT+W: answers whoever sent the last private message.</summary>
		public static void reply()
		{
			String name, tag;
			lock (sync) {
				name = lastFromName;
				tag = lastFromTag;
			}
			if (name == null) {
				SapiSpeech.speak("Nobody has sent you a private message yet.", SapiSpeech.SpeakFlag.interruptable);
				return;
			}
			askAndSend(tag, name, "Reply to " + name);
		}

		private static void askAndSend(String tag, String callSign, String label)
		{
			SapiSpeech.speak(label, SapiSpeech.SpeakFlag.interruptable);
			String text = Common.mainGUI.receiveInput("", false, label);
			if (String.IsNullOrWhiteSpace(text)) {
				SapiSpeech.speak("Canceled", SapiSpeech.SpeakFlag.interruptable);
				return;
			}
			send(tag, callSign, text);
		}

		/// <summary>
		/// Sends a private message and keeps a copy in your history. The server says if it couldn't be delivered.
		/// May wait for the server (with an older server, to find a player by call sign), so call it off the
		/// window's thread.
		/// </summary>
		/// <param name="tag">The player's server tag, or null to find them by call sign.</param>
		public static void send(String tag, String callSign, String text)
		{
			text = text == null ? "" : text.Trim();
			if (text.Length == 0 || String.IsNullOrWhiteSpace(callSign) || Client.closed)
				return;
			if (Client.serverHasMessaging)
				Client.sendCommand(CSCommon.cmd_privateMessage, tag ?? "", callSign, text);
			else {
				// Older servers only find players by tag.
				if (tag == null) {
					List<OnlinePlayer> all = allPlayers();
					OnlinePlayer found = all == null ? null : all.Find(p => String.Equals(p.name, callSign, StringComparison.OrdinalIgnoreCase));
					if (found == null) {
						if (all != null)
							SapiSpeech.speak(callSign + " isn't on the server any more, so your message wasn't sent.", SapiSpeech.SpeakFlag.interruptable);
						return;
					}
					tag = found.tag;
				}
				Client.sendCommand(CSCommon.cmd_chat, true, tag, text);
			}
			lock (sync) {
				if (String.Equals(lastFromName, callSign, StringComparison.OrdinalIgnoreCase) && tag != null)
					lastFromTag = tag;
			}
			SapiSpeech.speak("You say to " + callSign + ": " + text, SapiSpeech.SpeakFlag.interruptable);
			String record = "You to " + callSign + PrivateMarker + text;
			Client.addChatMessage(record);
			Common.mainGUI.addToHistory(record);
		}

		// ---- The chat room windows ----

		/// <summary>
		/// Runs a request to the server on a worker thread, for the chat room windows, which must not wait.
		/// One at a time, as the server's answers come back in order.
		/// </summary>
		public static void inBackground(Action work)
		{
			if (Interlocked.CompareExchange(ref backgroundBusy, 1, 0) != 0) {
				SapiSpeech.speak("Just a moment.", SapiSpeech.SpeakFlag.interruptable);
				return;
			}
			ThreadPool.QueueUserWorkItem(_ => {
				try {
					work();
				}
				catch (Exception e) {
					System.Diagnostics.Trace.WriteLine("Chat room request failed: " + e.Message);
				}
				finally {
					Interlocked.Exchange(ref backgroundBusy, 0);
				}
			});
		}

		/// <summary>
		/// In a chat room: reads a player's stats aloud and adds them to the chat history so they can be read again.
		/// </summary>
		public static void sayStatsInChat(String callSign)
		{
			inBackground(() => {
				String title;
				String[] lines;
				if (!ServerMenus.getPlayerStats(callSign, out title, out lines))
					return;
				Common.mainGUI.addToHistory(title);
				foreach (String line in lines)
					Common.mainGUI.addToHistory(line);
				SapiSpeech.speak(title + ". " + String.Join(". ", lines), SapiSpeech.SpeakFlag.interruptable);
			});
		}

		/// <summary>In a chat room: sends a private message without holding up the window.</summary>
		public static void sendFromChat(String tag, String callSign, String text)
		{
			if (String.IsNullOrWhiteSpace(text))
				return;
			if (tag != null || Client.serverHasMessaging)
				send(tag, callSign, text); // Only queues the message.
			else
				inBackground(() => send(tag, callSign, text));
		}

		/// <summary>In a chat room: gets everyone else on the server on a worker thread and hands them to show.</summary>
		public static void othersForChat(Action<List<OnlinePlayer>> show)
		{
			inBackground(() => {
				List<OnlinePlayer> others = otherPlayers();
				if (others == null)
					return;
				if (others.Count == 0) {
					SapiSpeech.speak("Nobody else is on the server right now.", SapiSpeech.SpeakFlag.interruptable);
					return;
				}
				show(others);
			});
		}
	}
}
