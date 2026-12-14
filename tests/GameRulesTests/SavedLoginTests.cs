using System;
using System.Collections.Generic;
using System.Text.Json;
using TDV;

/// <summary>
/// Checks saved logins (TDV/SavedLogins.cs): two accounts on one server, such as an admin call sign and a normal
/// one, each keep their own password. Before, only the last one used was kept, so the other was forgotten.
/// </summary>
static class SavedLoginTests
{
	public static void run(Action<String, bool, bool> check)
	{
		DateTime t = new DateTime(2026, 12, 14, 0, 0, 0, DateTimeKind.Utc);
		SavedServer s = new SavedServer { Name = "vps", Address = "vps.example" };
		s.Remember("Cory", "adminpass", t);
		s.Remember("Pilot", "playerpass", t.AddMinutes(1));
		check("Saved logins: the admin call sign keeps its password after logging on as another", true, s.PasswordFor("Cory") == "adminpass");
		check("Saved logins: the other call sign keeps its password", true, s.PasswordFor("Pilot") == "playerpass");
		check("Saved logins: call signs match in any case", true, s.PasswordFor(" cory ") == "adminpass");
		check("Saved logins: a call sign never gets another account's password", true, s.PasswordFor("Someone") == null);
		check("Saved logins: the last call sign is offered first", true, s.CallSign == "Pilot");
		check("Saved logins: both call signs are listed, newest first", true, String.Join(",", s.CallSigns()) == "Pilot,Cory");
		s.Remember("CORY", "newpass", t.AddMinutes(2));
		check("Saved logins: logging on again updates that call sign, not a new one", true, s.Logins.Count == 2 && s.PasswordFor("cory") == "newpass");

		// A save from v1.1.15 or earlier: one call sign and password, no Logins list.
		SavedServer old = JsonSerializer.Deserialize<SavedServer>("{\"Name\":\"vps\",\"Address\":\"vps.example\",\"CallSign\":\"Cory\",\"Password\":\"adminpass\"}");
		check("Older save: its password still fills in", true, old.PasswordFor("Cory") == "adminpass");
		old.Remember("Pilot", "playerpass", t);
		check("Older save: logging on as another call sign keeps the first one's password", true, old.PasswordFor("Cory") == "adminpass" && old.PasswordFor("Pilot") == "playerpass");

		// Survives being written to servers.json and read back.
		SavedServer back = JsonSerializer.Deserialize<List<SavedServer>>(JsonSerializer.Serialize(new List<SavedServer> { s }))[0];
		check("Saved logins: both passwords survive saving servers.json", true, back.PasswordFor("Cory") == "newpass" && back.PasswordFor("Pilot") == "playerpass");
	}
}
