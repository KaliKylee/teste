using System;
using System.IO;

namespace Celeste.Mod
{
	public static class patch_BOOT
	{
		public static void StartCelesteProcess(string gameDir, bool clearFNAEnv)
		{
			(AppContext.GetData("CelesteAndroid.Restart") as Action)?.Invoke();
		}
	}

	public static partial class patch_Everest
	{
		private static string AndroidGameDir => AppContext.GetData("CelesteAndroid.GameDir") as string ?? "/";

		public static string PathGame
		{
			get => AndroidGameDir;
			set { }
		}

		public static class patch_Loader
		{
			public static string PathMods
			{
				get => AppContext.GetData("CelesteAndroid.ModsDir") as string ?? Path.Combine(AppContext.GetData("CelesteAndroid.GameDir") as string ?? "/", "Mods");
				set { }
			}
		}
	}
}
