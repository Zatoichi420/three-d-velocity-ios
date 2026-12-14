/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Changes (2026): New file. A saved server and every call sign used on it, each with its own password, so a
* player with more than one account on a server (for example an admin account and a normal one) has all of
* them remembered. Before, only the last call sign and password were kept, so the other account's password
* was forgotten. Kept apart from SavedServers.cs, which needs the game's menus, so the tests can use it.
* Changes (2026, server names): a saved server takes the name the server gives itself, unless the player renamed
* it; and the game comes with a built-in server, so there is always at least one to join.
*/
using System;
using System.Collections.Generic;
using System.Linq;

namespace TDV
{
	public sealed class SavedLogin
	{
		public String CallSign { get; set; }
		public String Password { get; set; }
		public DateTime LastUsed { get; set; }
	}

	public sealed class SavedServer
	{
		/// <summary>
		/// Servers the game always offers, even to a brand new player. The name is used until the server says its own.
		/// </summary>
		public static readonly SavedServer[] BuiltIn = {
			new SavedServer { Name = "Dark Inversion Server", Address = "tdvserver.duckdns.org" }
		};

		public String Name { get; set; }
		public String Address { get; set; }
		/// <summary>The name the server last gave itself (its server-name setting), if it gives one.</summary>
		public String ServerName { get; set; }

		/// <summary>
		/// The saved servers followed by the built-in ones that aren't saved yet. A built-in server that has been
		/// connected to is saved like any other, so it isn't listed twice.
		/// </summary>
		public static List<SavedServer> WithBuiltIn(IEnumerable<SavedServer> saved, out int savedCount)
		{
			List<SavedServer> result = saved.ToList();
			savedCount = result.Count;
			foreach (SavedServer b in BuiltIn) {
				if (!result.Any(s => String.Equals(s.Address?.Trim(), b.Address, StringComparison.OrdinalIgnoreCase)))
					result.Add(new SavedServer { Name = b.Name, Address = b.Address });
			}
			return result;
		}

		/// <summary>The name this server had built in, or null if it isn't a built-in server.</summary>
		private String builtInName()
		{
			return BuiltIn.FirstOrDefault(b => String.Equals(b.Address, Address?.Trim(), StringComparison.OrdinalIgnoreCase))?.Name;
		}

		/// <summary>
		/// Takes the name the server gave itself, unless the player has named this server themselves (a name other
		/// than its address, the built-in name, or the name the server gave last time).
		/// </summary>
		public void ApplyServerName(String serverName)
		{
			if (String.IsNullOrWhiteSpace(serverName))
				return;
			serverName = serverName.Trim();
			bool playerNamed = !String.IsNullOrWhiteSpace(Name)
				&& !String.Equals(Name, Address, StringComparison.OrdinalIgnoreCase)
				&& !String.Equals(Name, ServerName, StringComparison.Ordinal)
				&& !String.Equals(Name, builtInName(), StringComparison.Ordinal);
			if (!playerNamed)
				Name = serverName;
			ServerName = serverName;
		}
		/// <summary>The call sign last used on this server.</summary>
		public String CallSign { get; set; }
		/// <summary>The password last used on this server (with CallSign). Kept so older saves still work.</summary>
		public String Password { get; set; }
		public DateTime LastUsed { get; set; }
		/// <summary>Every call sign used on this server, each with its own password.</summary>
		public List<SavedLogin> Logins { get; set; }

		private SavedLogin findLogin(String callSign)
		{
			if (Logins == null || String.IsNullOrWhiteSpace(callSign))
				return null;
			return Logins.FirstOrDefault(l => String.Equals(l.CallSign?.Trim(), callSign.Trim(), StringComparison.OrdinalIgnoreCase));
		}

		/// <summary>
		/// The saved password for this call sign on this server, or null if it has none saved. Never another call
		/// sign's password: sending that would only be refused as a wrong password, and count against the account.
		/// </summary>
		public String PasswordFor(String callSign)
		{
			SavedLogin l = findLogin(callSign);
			if (l != null)
				return l.Password ?? "";
			// Saves from before every call sign was kept: only the last one used.
			if (!String.IsNullOrWhiteSpace(CallSign) && String.Equals(CallSign.Trim(), callSign?.Trim(), StringComparison.OrdinalIgnoreCase))
				return Password ?? "";
			return null;
		}

		/// <summary>Records a successful log on, keeping the passwords of the other call signs used here.</summary>
		public void Remember(String callSign, String password, DateTime now)
		{
			if (Logins == null)
				Logins = new List<SavedLogin>();
			// Carry over the single login an older save held, so it isn't lost when another call sign is used.
			if (!String.IsNullOrWhiteSpace(CallSign) && findLogin(CallSign) == null)
				Logins.Add(new SavedLogin { CallSign = CallSign.Trim(), Password = Password ?? "", LastUsed = LastUsed });
			SavedLogin l = findLogin(callSign);
			if (l == null) {
				l = new SavedLogin();
				Logins.Add(l);
			}
			l.CallSign = callSign.Trim();
			l.Password = password ?? "";
			l.LastUsed = now;
			CallSign = l.CallSign;
			Password = l.Password;
			LastUsed = now;
		}

		/// <summary>The call signs used on this server, most recent first.</summary>
		public List<String> CallSigns()
		{
			if (Logins == null || Logins.Count == 0)
				return String.IsNullOrWhiteSpace(CallSign) ? new List<String>() : new List<String> { CallSign };
			return Logins.OrderByDescending(l => l.LastUsed).Select(l => l.CallSign).ToList();
		}
	}
}
