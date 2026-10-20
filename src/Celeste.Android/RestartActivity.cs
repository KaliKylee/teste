using Android.App;
using Android.Content;
using Android.OS;

namespace CelesteAndroid
{
	[Activity(
		Name = "org.celesteandroid.celeste.RestartActivity",
		Exported = false,
		NoHistory = true,
		ExcludeFromRecents = true,
		Theme = "@android:style/Theme.Translucent.NoTitleBar")]
	public class RestartActivity : Activity
	{
		public const string ExtraGame = "game_intent";
		public const string ExtraPid = "old_pid";

		protected override void OnCreate(Bundle? savedInstanceState)
		{
			base.OnCreate(savedInstanceState);
			int oldPid = Intent?.GetIntExtra(ExtraPid, -1) ?? -1;
#pragma warning disable CS0618, CA1422
			Intent? game = Intent?.GetParcelableExtra(ExtraGame) as Intent;
#pragma warning restore CS0618, CA1422
			if (oldPid > 0 && oldPid != Process.MyPid())
				Process.KillProcess(oldPid);
			new Handler(Looper.MainLooper!).PostDelayed(() =>
			{
				if (game != null)
					StartActivity(game);
				Finish();
			}, 600);
		}
	}
}
