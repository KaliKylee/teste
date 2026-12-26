using System;
using System.Collections.Generic;
using Android.App;
using Android.Util;
using Android.Views;

namespace CelesteAndroid
{
	internal static class FpsOptions
	{
		public const int Default = 60;

		public static int[] Supported(Activity activity)
		{
			var limits = new List<int> { 30, 60 };
			try
			{
				Display.Mode[]? modes = activity.WindowManager?.DefaultDisplay?.GetSupportedModes();
				if (modes == null || modes.Length == 0)
					return limits.ToArray();
				float maxRefresh = 0f;
				foreach (Display.Mode mode in modes)
					maxRefresh = Math.Max(maxRefresh, mode.RefreshRate);
				int maxFps = (int)Math.Round(maxRefresh);
				for (int fps = 90; fps <= maxFps; fps += 30)
				{
					if (HasRefreshMode(modes, fps))
						limits.Add(fps);
				}
				if (maxFps > 60 && maxFps % 30 != 0 && HasRefreshMode(modes, maxFps))
					limits.Add(maxFps);
				limits.Sort();
			}
			catch (Exception e)
			{
				Log.Warn(GameActivity.LogTag, "Limites de FPS: " + e.Message);
			}
			return limits.ToArray();
		}

		public static int Normalize(int fps, int[] allowed)
		{
			if (allowed.Length == 0)
				return Default;
			int best = allowed[0];
			int bestDelta = Math.Abs(best - fps);
			foreach (int value in allowed)
			{
				if (value == fps)
					return fps;
				int delta = Math.Abs(value - fps);
				if (delta < bestDelta)
				{
					best = value;
					bestDelta = delta;
				}
			}
			return best;
		}

		public static void ApplyRefreshRate(Activity activity, int fps)
		{
			try
			{
				Display.Mode[]? modes = activity.WindowManager?.DefaultDisplay?.GetSupportedModes();
				if (modes == null || modes.Length == 0)
					return;
				float target = fps <= 60 ? 60f : fps;
				Display.Mode? best = null;
				float bestDelta = float.MaxValue;
				foreach (Display.Mode mode in modes)
				{
					float delta = Math.Abs(mode.RefreshRate - target);
					if (delta < bestDelta)
					{
						bestDelta = delta;
						best = mode;
					}
				}
				if (best == null)
					return;
				WindowManagerLayoutParams? attrs = activity.Window?.Attributes;
				if (attrs != null && attrs.PreferredDisplayModeId != best.ModeId)
				{
					attrs.PreferredDisplayModeId = best.ModeId;
					activity.Window!.Attributes = attrs;
					Log.Info(GameActivity.LogTag, $"Modo de tela: {best.ModeId} ({best.RefreshRate:0.##} Hz) para {fps} FPS");
				}
			}
			catch (Exception e)
			{
				Log.Warn(GameActivity.LogTag, "Não foi possível pedir o modo de tela: " + e.Message);
			}
		}

		private static bool HasRefreshMode(Display.Mode[] modes, int fps)
		{
			float tolerance = Math.Max(2.0f, fps * 0.02f);
			foreach (Display.Mode mode in modes)
			{
				if (Math.Abs(mode.RefreshRate - fps) <= tolerance)
					return true;
			}
			return false;
		}
	}
}
