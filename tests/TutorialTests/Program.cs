using System;
using BPCSharedComponent.Input;
using TDV.Tutorial;

static class Program
{
	static int failures;

	static void check(String name, String expected, String actual)
	{
		bool ok = expected == actual;
		Console.WriteLine((ok ? "PASS " : "FAIL ") + name + (ok ? "" : " (expected \"" + expected + "\", got \"" + actual + "\")"));
		if (!ok)
			failures++;
	}

	static void check(String name, bool expected, bool actual)
	{
		check(name, expected.ToString(), actual.ToString());
	}

	static int Main()
	{
		KeyNames.isMac = false;
		// Key names
		check("Letter", "A", KeyNames.name(Key.A));
		check("Number row", "1", KeyNames.name(Key.D1));
		check("Function key", "F12", KeyNames.name(Key.F12));
		check("Arrow", "Left arrow", KeyNames.name(Key.Left));
		check("Page Down", "Page Down", KeyNames.name(Key.PageDown));
		check("Grave (chat key)", "Grave accent", KeyNames.name(Key.Grave));
		check("Number pad", "Number pad 7", KeyNames.name(Key.NumberPad7));
		check("No key", null, KeyNames.name(Key.Unknown));
		check("Unlisted key falls back to its name in words", "Media select", KeyNames.name(Key.MediaSelect));

		// Combinations as the key map stores them: modifier -1 (none) or a modifier key, then the key
		check("Key with no modifier", "Space", KeyNames.combo(-1, (long)Key.Space));
		check("Modifier 0 is no modifier too", "Space", KeyNames.combo(0, (long)Key.Space));
		check("Shift combination", "Shift plus Left arrow", KeyNames.combo((long)Key.LeftShift, (long)Key.Left));
		check("Alt combination", "Alt plus F6", KeyNames.combo((long)Key.LeftAlt, (long)Key.F6));
		check("Right Control reads as Control", "Control plus F", KeyNames.combo((long)Key.RightControl, (long)Key.F));
		check("Cleared key has no name", null, KeyNames.combo(-1, (long)Key.Unknown));
		check("Enter as 'no modifier' from the key mapping menu", "M", KeyNames.combo((long)Key.Return, (long)Key.M));
		KeyNames.isMac = true;
		check("Mac says Option", "Option plus F6", KeyNames.combo((long)Key.LeftAlt, (long)Key.F6));
		KeyNames.isMac = false;
		check("Words from an action name", "Throttle up", KeyNames.splitWords("throttleUp"));
		check("Words with a number", "Switch to weapon 1", KeyNames.splitWords("switchToWeapon1"));

		// Lesson text
		Func<String, String> controls = t => t == "fireWeapon" ? "Space" : t == "status:speed" ? "F2" : null;
		check("Tokens filled", "Fire with Space, then check speed with F2.", TutorialText.fill("Fire with {fireWeapon}, then check speed with {status:speed}.", controls));
		check("Unknown token left as it is", "Press {nothing}.", TutorialText.fill("Press {nothing}.", controls));
		check("Unclosed brace left alone", "Odd { text", TutorialText.fill("Odd { text", controls));
		check("No tokens", "Plain.", TutorialText.fill("Plain.", controls));

		// Hints for a stuck player: 20 seconds, then 30 more, then every 45
		StuckTimer timer = new StuckTimer(0);
		check("No hint at 19 seconds", false, timer.due(19000));
		check("Hint at 20 seconds", true, timer.due(20000));
		check("Not again right away", false, timer.due(20500));
		check("Second hint 30 seconds later", true, timer.due(50000));
		check("Third hint 45 seconds later, not 30", false, timer.due(80000));
		check("Third hint at 45", true, timer.due(95000));
		timer.reset(100000);
		check("A new instruction restarts the wait", false, timer.due(110000));

		// Compass sums for the turn-toward-the-sound exercise
		check("Normalize negative", "350", Heading.normalize(-10).ToString());
		check("Turn right across north", "20", Heading.turnNeeded(350, 10).ToString());
		check("Turn left across north", "-20", Heading.turnNeeded(10, 350).ToString());
		check("Straight behind", "180", Heading.turnNeeded(0, 180).ToString());
		check("Close enough is straight ahead", "straight ahead", Heading.describeTurn(-8));
		check("Left", "to your left", Heading.describeTurn(-90));
		check("A little right", "a little to your right", Heading.describeTurn(30));
		check("Behind", "behind you", Heading.describeTurn(170));

		Console.WriteLine(failures == 0 ? "All tutorial tests passed." : failures + " tutorial test(s) failed.");
		return failures == 0 ? 0 : 1;
	}
}
