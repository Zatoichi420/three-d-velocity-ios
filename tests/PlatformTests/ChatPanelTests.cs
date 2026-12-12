/* Checks for the spoken chat room on the Mac and Linux (ChatPanel). See PlatformTests.csproj. */
using System.Collections.Generic;
using BPCSharedComponent.Platform.Sdl;

internal static partial class Program
{
	private static void chatPanel()
	{
		ChatPanel p = new ChatPanel();
		p.SetMembers(new[] {
			new KeyValuePair<string, string>("3", "zed"),
			new KeyValuePair<string, string>("1", "Alpha"),
			new KeyValuePair<string, string>("2", "bravo")
		});
		p.Start(); // The list is filled before the room opens and must survive it.
		check("chat: starts in the message box", p.Current == ChatPanel.Area.message);
		check("chat: arrows in the message box are left to it", p.Key(ChatPanel.KeyUp, false, "hi") == null);
		check("chat: typing in the message box is left to it", p.Typed("a") == null);

		check("chat: TAB to an empty history", p.Key(ChatPanel.KeyTab, false, "") == "Chat history, blank");
		check("chat: SHIFT+TAB back to the message", p.Key(ChatPanel.KeyTab, true, "hi") == "Chat message, hi");

		p.AddHistory("one");
		p.AddHistory("two");
		p.AddHistory("three");
		check("chat: TAB to history reads the newest line", p.Key(ChatPanel.KeyTab, false, "") == "Chat history, 3 lines. three");
		check("chat: up reads the line before", p.Key(ChatPanel.KeyUp, false, "") == "two");
		check("chat: home reads the first line", p.Key(ChatPanel.KeyHome, false, "") == "one");
		check("chat: up at the top says so", p.Key(ChatPanel.KeyUp, false, "") == "Top. one");
		check("chat: end reads the last line", p.Key(ChatPanel.KeyEnd, false, "") == "three");
		p.AddHistory("four");
		check("chat: reading the newest line follows new lines", p.Key(ChatPanel.KeyLeft, false, "") == "four");
		check("chat: down at the bottom says so", p.Key(ChatPanel.KeyDown, false, "") == "Bottom. four");
		check("chat: backspace in the history deletes nothing", p.Key(ChatPanel.KeyBackspace, false, "hi") == "");
		check("chat: typing in the history is refused", p.Typed("x").StartsWith("Read only"));
		check("chat: ENTER in the history is left to the window (sends the message)", p.Key(40, false, "") == null);

		check("chat: TAB to the list, sorted", p.Key(ChatPanel.KeyTab, false, "") == "Participants, list, Alpha, 1 of 3");
		check("chat: down in the list", p.Key(ChatPanel.KeyDown, false, "") == "bravo, 2 of 3");
		check("chat: first letter in the list", p.Typed("z") == "zed, 3 of 3");
		p.AddMember("4", "Charlie");
		check("chat: selection kept when someone joins", p.Key(ChatPanel.KeyLeft, false, "") == "Charlie, 3 of 4");
		p.RemoveMember("1");
		check("chat: removed by id", p.MembersSummary() == "3 in the room: bravo, Charlie, zed");
		check("chat: selection kept when someone else leaves", p.Key(ChatPanel.KeyRight, false, "") == "zed, 3 of 3");
		p.RemoveMember("3");
		check("chat: selected member leaving moves to a neighbour", p.Key(ChatPanel.KeyEnd, false, "") == "Charlie, 2 of 2");
		check("chat: TAB wraps to the message", p.Key(ChatPanel.KeyTab, false, "") == "Chat message, blank");

		for (int i = 0; i < ChatPanel.MaxHistory + 20; i++)
			p.AddHistory("line " + i);
		p.Key(ChatPanel.KeyTab, false, "");
		check("chat: history is capped", p.Key(ChatPanel.KeyHome, false, "") == "line 20");

		p.Reset();
		check("chat: leaving empties the list", p.MembersSummary() == "Nobody else is here.");
	}
}
