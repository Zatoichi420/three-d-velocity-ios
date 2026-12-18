/* This source is provided under the GNU AGPLv3 license; see the LICENSE file in the repository root.
* Original game copyright (C) Munawar Bijani. iOS platform switch added 2026.
*/
using BPCSharedComponent.Platform;
using TDV.iOS;

namespace TDV
{
	internal static class ClientPlatform
	{
		public static void Install()
		{
			AudioSettings.Current = AudioSettings.Load(Addendums.File.appPath);
			IosPlatform.Install(AudioSettings.Current);
		}

		public static void RunGameWindow()
		{
			IosGameWindow.Run();
		}
	}
}
