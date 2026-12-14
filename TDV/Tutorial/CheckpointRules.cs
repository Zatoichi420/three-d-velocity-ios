/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Added in 2026: checkpoints after a crash in training or the spoken tutorial.
*/
using System;

namespace TDV.Tutorial
{
	/// <summary>
	/// The pure part of training checkpoints (TrainingCheckpoint): which section a crash goes back to, how high the
	/// retry starts and what the menu after a crash says. Kept free of the game so tests/TutorialTests can check it.
	/// Lessons are numbered from 0, as in TutorialSession.lessonTitles; the last one is the landing.
	/// </summary>
	public static class CheckpointRules
	{
		/// <summary>
		/// The recorded training's checkpoint for a lesson. It has no basics or finding-your-way lessons, so the
		/// basics and taking off both go back to the runway (0), and finding your way goes on to the aerobatics (5).
		/// </summary>
		public static int trainingCheckpoint(int lesson, int lessonCount)
		{
			if (lesson <= 1)
				return 0;
			if (lesson == 4)
				return 5;
			return Math.Min(lesson, lessonCount - 1);
		}

		/// <summary>How high a flight starting at this lesson begins, in feet. The landing starts lower, so a retry is quick.</summary>
		public static float startHeight(int lesson, int lessonCount)
		{
			return lesson == lessonCount - 1 ? 6000f : 12000f;
		}

		/// <summary>The question asked back at the main menu after a crash.</summary>
		public static string question(int lesson, bool tutorial, string[] titles)
		{
			string where;
			if (tutorial)
				where = " in lesson " + (lesson + 1) + ", " + titles[lesson] + ".";
			else
				where = lesson == 0 ? "." : " during " + titles[lesson].ToLowerInvariant() + ".";
			return "You crashed" + where + " What would you like to do?";
		}

		/// <summary>
		/// The menu after a crash: try again, start over (left out when trying again already starts from the
		/// beginning), and back to the main menu, always last. The tutorial says lesson numbers; the recorded
		/// training, which has none, names the part of the flight.
		/// </summary>
		public static string[] choices(int lesson, bool tutorial, bool controller, string[] titles)
		{
			string title = titles[lesson].ToLowerInvariant();
			string air = lesson >= 2 ? " You'll start in the air at " + startHeight(lesson, titles.Length).ToString("#,0", System.Globalization.CultureInfo.InvariantCulture) + " feet"
				+ (controller ? ", so set your throttle to about halfway straight away." : ".") : "";
			string again;
			if (tutorial)
				again = lesson == 0 ? "Try again from the start of the tutorial" : "Try lesson " + (lesson + 1) + ", " + title + ", again." + air;
			else
				again = lesson == 0 ? "Start training again from the runway" : "Try " + title + " again." + air;
			if (lesson == 0)
				return new string[] { again, "Back to the main menu" };
			return new string[] {
				again,
				tutorial ? "Start the tutorial from the beginning" : "Start training over from the runway",
				"Back to the main menu"
			};
		}
	}
}
