using System;
using System.IO;
using System.Text;
using Android.App;
using Android.Content;
using Android.Graphics;
using Android.Util;
using Android.Views;
using Android.Widget;
using Path = System.IO.Path;

namespace CelesteAndroid
{
	internal static class LogViewer
	{
		private const int ViewChars = 100_000;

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
				.SetNeutralButton(L.SaveLog, (IDialogInterfaceOnClickListener?)null)!
				.SetNegativeButton(L.ClearLog, (IDialogInterfaceOnClickListener?)null)!
				.Create()!;
			dialog.DismissEvent += (_, _) => onClosed?.Invoke();
			dialog.Show();

			DisplayMetrics metrics = activity.Resources!.DisplayMetrics!;
			dialog.Window!.SetLayout((int)(metrics.WidthPixels * 0.94f), (int)(metrics.HeightPixels * 0.92f));
			scroll.Post(() => scroll.FullScroll(FocusSearchDirection.Down));

			dialog.GetButton((int)DialogButtonType.Positive)!.Click += (_, _) =>
			{
				try
				{
					var clipboard = (ClipboardManager)activity.GetSystemService(Context.ClipboardService)!;
					clipboard.PrimaryClip = ClipData.NewPlainText("log", text.Text);
					Toast.MakeText(activity, L.LogCopied, ToastLength.Short)!.Show();
				}
				catch (Exception e)
				{
					Toast.MakeText(activity, e.Message, ToastLength.Long)!.Show();
				}
			};
			dialog.GetButton((int)DialogButtonType.Neutral)!.Click += (_, _) =>
			{
				try
				{
					string location = SaveToDownloads(activity, AppLog.ReadAll(activity, 1_000_000));
					Toast.MakeText(activity, L.LogSaved(location), ToastLength.Long)!.Show();
				}
				catch (Exception e)
				{
					Toast.MakeText(activity, e.Message, ToastLength.Long)!.Show();
				}
			};
			dialog.GetButton((int)DialogButtonType.Negative)!.Click += (_, _) =>
			{
				AppLog.Clear(activity);
				text.Text = L.LogEmpty;
			};
		}

		private static string SaveToDownloads(Activity activity, string content)
		{
			string name = $"celeste-log-{DateTime.Now:yyyyMMdd-HHmmss}.txt";
			if (OperatingSystem.IsAndroidVersionAtLeast(29))
			{
				var values = new ContentValues();
				values.Put("_display_name", name);
				values.Put("mime_type", "text/plain");
				values.Put("relative_path", "Download");
				Android.Net.Uri? uri = activity.ContentResolver!.Insert(Android.Net.Uri.Parse("content://media/external/downloads")!, values);
				if (uri == null)
					throw new IOException("Não foi possível criar o arquivo em Downloads.");
				using Stream stream = activity.ContentResolver.OpenOutputStream(uri)!;
				using var writer = new StreamWriter(stream, new UTF8Encoding(false));
				writer.Write(content);
				return "Downloads/" + name;
			}
			string path = Path.Combine(activity.GetExternalFilesDir(null)!.AbsolutePath, name);
			File.WriteAllText(path, content);
			return path;
		}
	}
}
