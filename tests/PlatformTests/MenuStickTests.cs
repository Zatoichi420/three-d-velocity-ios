using System;
using BPCSharedComponent.Input;

internal static partial class Program
{
	/// <summary>A gamepad's left stick in menus: one step per push, repeats when held, ignores drift.</summary>
	private static void menuStick()
	{
		Console.WriteLine("Left stick in menus:");
		MenuStick s = new MenuStick();
		check("centered does nothing", s.Step(0, 0, 0) == 0);
		check("drift does nothing", s.Step(0.3, -0.2, 10) == 0);
		check("down is the next item", s.Step(0, 1, 20) == 1);
		check("held down doesn't step again at once", s.Step(0, 1, 100) == 0);
		check("held down repeats after half a second", s.Step(0, 0.9, 20 + MenuStick.RepeatAfterMs) == 1);
		check("then repeats quickly", s.Step(0, 0.9, 20 + MenuStick.RepeatAfterMs + MenuStick.RepeatEveryMs) == 1);
		check("half way back is not a push", s.Step(0, 0.5, 700) == 0);
		check("let go", s.Step(0, 0, 2100) == 0);
		check("up is the item before", s.Step(0, -1, 2200) == -1);
		check("straight from up to down counts", s.Step(0, 1, 2250) == 1);
		s.Step(0, 0, 2300);
		check("right is the next item", s.Step(1, 0.2, 2400) == 1);
		s.Step(0, 0, 2500);
		check("left is the item before", s.Step(-0.8, 0.1, 2600) == -1);
		s.Step(0, 0, 2700);
		MenuStick opened = new MenuStick();
		opened.Prime(0, 1);
		check("a stick held as a menu opens doesn't move it", opened.Step(0, 1, 0) == 0 && opened.Step(0, 1, 5000) == 0);
		check("once let go, the next push counts", opened.Step(0, 0, 5100) == 0 && opened.Step(0, 1, 5200) == 1);
	}
}
