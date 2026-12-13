/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Added in 2026: the "Choose your jet" menu (main menu and hangar), and which jet the player flies.
*/
using System;
using System.Collections.Generic;

namespace TDV
{
	public static partial class Jets
	{
		/// <summary>
		/// Set while a saved game is loading: the jet that game was saved with, so loading never swaps jets
		/// mid-mission. Null otherwise.
		/// </summary>
		public static Jet loadedGameJet;

		/// <summary>The jet the player flies in a new flight.</summary>
		public static Jet forPlayer()
		{
			if (loadedGameJet != null && Options.isLoading)
				return loadedGameJet;
			return byId(Options.jetType);
		}
	}

	/// <summary>The spoken "Choose your jet" menu.</summary>
	public static class JetMenu
	{
		/// <summary>
		/// Lets the player pick a jet: the list says each jet's name and a few words, choosing one reads its
		/// description and figures, then asks to confirm. Saves the choice and, online, tells the server.
		/// </summary>
		public static void choose()
		{
			IList<Jet> jets = Jets.All;
			int index = 0;
			for (int i = 0; i < jets.Count; i++)
				if (jets[i].Id == Options.jetType)
					index = i;
			while (true) {
				String[] items = new String[jets.Count];
				for (int i = 0; i < jets.Count; i++)
					items[i] = jets[i].Name + (jets[i].Id == Options.jetType ? " (your jet)" : "") + ": " + jets[i].Summary;
				int choice = GameFlow.spokenMenu("Choose your jet. You're flying the " + Jets.byId(Options.jetType).Name + ".", items, index);
				if (choice < 0 || choice >= jets.Count)
					return;
				index = choice;
				Jet j = jets[choice];
				int confirm = GameFlow.spokenMenu(j.Name + ". " + j.Description + " " + j.statsText(),
					new String[] { "Fly the " + j.Name, "Back to the jet list", "Hear about the " + j.Name + " again" }, 0);
				while (confirm == 2)
					confirm = GameFlow.spokenMenu(j.Name + ". " + j.Description + " " + j.statsText(),
						new String[] { "Fly the " + j.Name, "Back to the jet list", "Hear about the " + j.Name + " again" }, 0);
				if (confirm != 0)
					continue;
				Options.jetType = j.Id;
				Options.writeToFile();
				if (Options.isPlayingOnline && Client.serverKnowsJets)
					Client.sendJetType();
				SapiSpeech.speak("You'll fly the " + j.Name + ". Training always uses the original jet.", SapiSpeech.SpeakFlag.interruptable);
				return;
			}
		}
	}
}
