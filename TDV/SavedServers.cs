/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Changes (2026): New file. A list of saved multiplayer servers to pick from, instead of typing the address
* every time. Servers are saved automatically after a successful connection and can be renamed or removed.
* Changes (2026): every call sign used on a server keeps its own saved password (SavedLogins.cs), so switching
* between two accounts on one server no longer forgets the other one's password.
* Changes (2026, server names): servers are listed by the name they give themselves, and the built-in server
* (SavedServer.BuiltIn) is always in the list.
*/
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace TDV
{
	public static class SavedServers
	{
		private static List<SavedServer> servers;

		private static String path
		{
			get { return Addendums.File.appPath + "/servers.json"; }
		}

		private static List<SavedServer> list
		{
			get
			{
				if (servers == null)
					load();
				return servers;
			}
		}

		private static void load()
		{
			servers = new List<SavedServer>();
			try {
				if (File.Exists(path))
					servers = JsonSerializer.Deserialize<List<SavedServer>>(File.ReadAllText(path)) ?? new List<SavedServer>();
			}
			catch (Exception e) {
				System.Diagnostics.Trace.WriteLine("Could not read saved servers: " + e.Message);
				servers = new List<SavedServer>();
			}
			servers.RemoveAll(s => String.IsNullOrWhiteSpace(s.Address));
			// Players who connected before this list existed keep their last server.
			if (!File.Exists(path) && !String.IsNullOrWhiteSpace(Options.ipOrDomain))
				servers.Add(new SavedServer { Name = Options.ipOrDomain, Address = Options.ipOrDomain, CallSign = Options.callSign, LastUsed = DateTime.UtcNow });
		}

		private static void save()
		{
			try {
				File.WriteAllText(path, JsonSerializer.Serialize(list, new JsonSerializerOptions { WriteIndented = true }));
			}
			catch (Exception e) {
				System.Diagnostics.Trace.WriteLine("Could not save servers: " + e.Message);
			}
		}

		private static SavedServer find(String address)
		{
			return list.FirstOrDefault(s => String.Equals(s.Address, address, StringComparison.OrdinalIgnoreCase));
		}

		/// <summary>The call sign last used on this server, or the last call sign used anywhere.</summary>
		public static String callSignFor(String address)
		{
			SavedServer s = find(address);
			return s != null && !String.IsNullOrWhiteSpace(s.CallSign) ? s.CallSign : Options.callSign;
		}

		/// <summary>The call signs used on this server, most recent first.</summary>
		public static List<String> callSignsFor(String address)
		{
			SavedServer s = find(address);
			return s == null ? new List<String>() : s.CallSigns();
		}

		/// <summary>
		/// The password saved for this call sign on this server. Blank if this call sign has none saved here,
		/// rather than another account's password.
		/// </summary>
		public static String passwordFor(String address, String callSign)
		{
			SavedServer s = find(address);
			String saved = s?.PasswordFor(callSign);
			if (saved != null)
				return saved;
			// A server not in the list yet: the last password used anywhere, if it was for this call sign.
			if (s == null && String.Equals(Options.callSign?.Trim(), callSign?.Trim(), StringComparison.OrdinalIgnoreCase))
				return Options.onlinePassword ?? "";
			return "";
		}

		/// <summary>
		/// Saves (or updates) a server after a successful connection, so it is first in the list next time.
		/// serverName is the name the server gave itself, or null for a server too old to say.
		/// </summary>
		public static void remember(String address, String callSign, String password, String serverName = null)
		{
			SavedServer s = find(address);
			if (s == null) {
				SavedServer builtIn = SavedServer.BuiltIn.FirstOrDefault(b => String.Equals(b.Address, address?.Trim(), StringComparison.OrdinalIgnoreCase));
				s = new SavedServer { Name = builtIn?.Name ?? address, Address = address };
				list.Add(s);
			}
			s.ApplyServerName(serverName);
			s.Remember(callSign, password, DateTime.UtcNow);
			save();
		}

		/// <summary>
		/// Lets the player pick a saved server, type a new address, or rename and remove saved servers.
		/// </summary>
		/// <returns>The address to connect to, or null if the player backed out.</returns>
		public static String chooseAddress()
		{
			while (true) {
				int savedCount;
				// Saved servers, most recent first, then the built-in server if it isn't saved yet.
				List<SavedServer> sorted = SavedServer.WithBuiltIn(list.OrderByDescending(s => s.LastUsed), out savedCount);
				List<String> items = sorted.Select(s => s.Name == s.Address ? s.Name : s.Name + ", " + s.Address).ToList();
				int newIndex = items.Count;
				items.Add("Connect to a new server");
				if (savedCount > 0) {
					items.Add("Rename a saved server");
					items.Add("Remove a saved server");
				}
				String intro = savedCount == 0
					? "Choose a server. Servers you connect to are saved here."
					: "Choose a server. " + savedCount + (savedCount == 1 ? " saved server." : " saved servers.");
				int choice = Common.GenerateMenu(intro, items.ToArray(), Common.getIncDecVol());
				if (choice == -1)
					return null;
				if (choice < newIndex)
					return sorted[choice].Address;
				if (choice == newIndex) {
					SapiSpeech.speak("Enter the IP address or domain to connect to.", SapiSpeech.SpeakFlag.interruptable);
					String address = Common.mainGUI.receiveInput();
					if (!String.IsNullOrWhiteSpace(address))
						return address.Trim();
					continue;
				}
				bool rename = choice == newIndex + 1;
				int which = Common.GenerateMenu(rename ? "Which server do you want to rename?" : "Which server do you want to remove?",
					items.Take(savedCount).ToArray(), Common.getIncDecVol());
				if (which == -1)
					continue;
				if (rename) {
					SapiSpeech.speak("Enter a name for " + sorted[which].Address + ".", SapiSpeech.SpeakFlag.interruptable);
					String name = Common.mainGUI.receiveInput(sorted[which].Name, false);
					if (!String.IsNullOrWhiteSpace(name)) {
						sorted[which].Name = name.Trim();
						save();
						SapiSpeech.speak("Renamed.", SapiSpeech.SpeakFlag.interruptable);
					}
				} else {
					list.Remove(sorted[which]);
					save();
					SapiSpeech.speak("Removed " + sorted[which].Name + ".", SapiSpeech.SpeakFlag.interruptable);
				}
			}
		}
	}
}
