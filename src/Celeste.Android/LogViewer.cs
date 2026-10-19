using System;
using Android.App;
using Android.Content;
using Android.Graphics;
using Android.Util;
using Android.Views;
using Android.Widget;

namespace CelesteAndroid
{
	internal static class LogViewer
	{
		private const int ViewChars = 100_000;
		private const int ShareChars = 200_000;

		public static void Show(Activity activity, Action? onClosed = null)
		{
			string full = AppLog.ReadAll(activity);
			if (string.IsNullOrWhiteSpace(full))
				full = L.LogEmpty;

			var text = new TextView(activity) { Typeface = Typeface.Monospace };
			text.SetTextSize(ComplexUnitType.Sp, 10);
			text.SetTextIsSelectable(true);
			text.Text = full.Length > ViewChars ? full[^ViewChars..] : full;
			int pad = (int)TypedValue.ApplyDimension(ComplexUnitType.Dip, 10, activity.Resources!.DisplayMetrics);
			text.SetPadding(pad, pad, pad, pad);

			var scroll = new ScrollView(activity);
			scroll.AddView(text);

			var dialog = new AlertDialog.Builder(activity)!
				.SetTitle(L.LogsMenu)!
				.SetView(scroll)!
				.SetPositiveButton(L.CopyLog, (IDialogInterfaceOnClickListener?)null)!
				.SetNeutralButton(L.ShareLog, (IDialogInterfaceOnClickListener?)null)!
				.SetNegativeButton(L.ClearLog, (IDialogInterfaceOnClickListener?)null)!
				.Create()!;
			dialog.DismissEvent += (_, _) => onClosed?.Invoke();
			dialog.Show();

			DisplayMetrics metrics = activity.Resources!.DisplayMetrics!;
			dialog.Window!.SetLayout((int)(metrics.WidthPixels * 0.94f), (int)(metrics.HeightPixels * 0.92f));
			scroll.Post(() => scroll.FullScroll(FocusSearchDirection.Down));

			dialog.GetButton((int)DialogButtonType.Positive)!.Click += (_, _) =>
			{
				var clipboard = (ClipboardManager)activity.GetSystemService(Context.ClipboardService)!;
				clipboard.PrimaryClip = ClipData.NewPlainText("log", AppLog.ReadAll(activity));
				Toast.MakeText(activity, L.LogCopied, ToastLength.Short)!.Show();
			};
			dialog.GetButton((int)DialogButtonType.Neutral)!.Click += (_, _) =>
			{
				string all = AppLog.ReadAll(activity, ShareChars);
				var send = new Intent(Intent.ActionSend);
				send.SetType("text/plain");
				send.PutExtra(Intent.ExtraText, all);
				activity.StartActivity(Intent.CreateChooser(send, L.ShareLog));
			};
			dialog.GetButton((int)DialogButtonType.Negative)!.Click += (_, _) =>
			{
				AppLog.Clear(activity);
				text.Text = L.LogEmpty;
			};
		}
	}
}
