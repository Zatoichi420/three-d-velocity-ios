using System;
using TDV;
using Line = TDV.BrawlAlignment.Line;

/// <summary>Brawl alignment beeps (forum request: hard to find the opponent in brawls).</summary>
static class BrawlAlignmentTests
{
	public static void run(Action<String, bool, bool> check)
	{
		check("Brawl: same column, opponent further up the room is ahead", true, BrawlAlignment.lineFrom(3, 3, 3, 15) == Line.ahead);
		check("Brawl: same column, opponent lower is behind", true, BrawlAlignment.lineFrom(3, 15, 3, 3) == Line.behind);
		check("Brawl: same row, opponent to the left", true, BrawlAlignment.lineFrom(5, 4, 2, 4) == Line.left);
		check("Brawl: same row, opponent to the right", true, BrawlAlignment.lineFrom(5, 4, 8, 4) == Line.right);
		check("Brawl: diagonal is not lined up", true, BrawlAlignment.lineFrom(3, 3, 4, 4) == Line.none);

		BrawlAlignment.Watcher w = new BrawlAlignment.Watcher();
		check("Brawl beeps: silent while not lined up", true, w.update(Line.none, 0) == Line.none);
		check("Brawl beeps: beep on coming into line", true, w.update(Line.ahead, 100) == Line.ahead);
		check("Brawl beeps: no beep every frame while still lined up", true, w.update(Line.ahead, 200) == Line.none);
		check("Brawl beeps: repeat after two seconds in line", true, w.update(Line.ahead, 2100) == Line.ahead);
		check("Brawl beeps: beep at once on moving to another line", true, w.update(Line.left, 2200) == Line.left);
		w.update(Line.none, 2300);
		check("Brawl beeps: beep again on coming back into line", true, w.update(Line.left, 2400) == Line.left);

		byte[] wave = BrawlAlignment.makeWave(Line.ahead);
		check("Brawl beeps: tone is a wave file", true, wave.Length > 44 && wave[0] == 'R' && wave[8] == 'W');
		check("Brawl beeps: side tone is a different sound", true, BrawlAlignment.makeWave(Line.left).Length != wave.Length);
	}
}
