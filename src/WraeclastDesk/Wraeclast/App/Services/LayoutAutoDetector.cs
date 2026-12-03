using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using Wraeclast.App.Ancients;
using Wraeclast.App.Windows;

namespace Wraeclast.App.Services;

internal sealed record LayoutOrientation(int VariantIndex, int RotationSteps, bool FlipH, bool FlipV, float Confidence);

/// <summary>
/// Estimates the rolled zone layout orientation (variant + isometric rotation + mirror)
/// by analyzing either the top-right corner minimap OR the full-screen Tab overlay map,
/// matching against the active VectorLayoutSeed's (Entrance -> Terrain Centroid) vector
/// using true PoE isometric world-space rotations. Purely screen-based (no memory reading).
/// </summary>
internal static class LayoutAutoDetector
{
	private const int GridSize = 24;

	/// <summary>
	/// Primary entry point: when the full-screen Tab map is open in the center of the screen,
	/// runs a fast WinRT OCR pass (~35ms) to locate the exact entrance label (previous zone name)
	/// and any visible exit/landmark labels on the Tab map for near-100% deterministic orientation.
	/// Falls back to wall-contour detection when no Tab-map labels are visible.
	/// </summary>
	public static LayoutOrientation? DetectBest(
		OcrEngineService ocr,
		Rectangle screenBounds,
		ZoneLayoutData zone,
		string? previousArea,
		Rectangle? excludeOverlay = null,
		VectorLayoutSeed? activeSeed = null)
	{
		if ((zone.Variants.Count == 0 && activeSeed == null) || screenBounds.Width < 640 || screenBounds.Height < 480)
		{
			return null;
		}

		// 1. Try Tab-Map OCR landmark detection first (highest accuracy when Tab map is open!)
		LayoutOrientation? ocrMatch = DetectFromTabOcr(ocr, screenBounds, zone, previousArea, excludeOverlay, activeSeed);
		if (ocrMatch != null)
		{
			return ocrMatch;
		}

		// 2. Fallback to corner minimap / Tab wall contour analysis
		return Detect(screenBounds, zone, excludeOverlay, activeSeed);
	}

	private static LayoutOrientation? DetectFromTabOcr(
		OcrEngineService ocr,
		Rectangle screenBounds,
		ZoneLayoutData zone,
		string? previousArea,
		Rectangle? excludeOverlay,
		VectorLayoutSeed? activeSeed)
	{
		int tx = screenBounds.Left + (int)(screenBounds.Width * 0.06);
		int ty = screenBounds.Top + (int)(screenBounds.Height * 0.04);
		int tw = (int)(screenBounds.Width * 0.88);
		int th = (int)(screenBounds.Height * 0.80);
		Rectangle tabRect = new Rectangle(tx, ty, Math.Max(200, tw), Math.Max(200, th));

		IReadOnlyList<OcrTextLine> lines;
		using (Bitmap bmp = OcrEngineService.CaptureRegion(tabRect))
		{
			lines = ocr.RecognizeLines(bmp, invert: true, upscale: 1);
		}
		if (lines.Count == 0) return null;

		PointF? foundEntrance = null;
		List<(LayoutMarker Pin, PointF ScreenNorm)> foundPins = new List<(LayoutMarker, PointF)>();
		IReadOnlyList<LayoutMarker> pins = activeSeed != null
			? activeSeed.Pins
			: (zone.Variants.Count > 0 ? zone.Variants[0].Markers : Array.Empty<LayoutMarker>());

		foreach (OcrTextLine line in lines)
		{
			string txt = line.Text.Trim();
			if (txt.Length < 4) continue;

			// Ignore text inside our own overlay window
			int absX = tabRect.X + line.Bounds.X + line.Bounds.Width / 2;
			int absY = tabRect.Y + line.Bounds.Y + line.Bounds.Height / 2;
			if (excludeOverlay.HasValue && !excludeOverlay.Value.IsEmpty && excludeOverlay.Value.Contains(absX, absY))
			{
				continue;
			}

			float nx = (float)(line.Bounds.X + line.Bounds.Width / 2.0) / tabRect.Width;
			float ny = (float)(line.Bounds.Y + line.Bounds.Height / 2.0) / tabRect.Height;

			if (foundEntrance == null && !string.IsNullOrWhiteSpace(previousArea) && FuzzyAreaMatch(txt, previousArea))
			{
				foundEntrance = new PointF(nx, ny);
				continue;
			}

			foreach (LayoutMarker pin in pins)
			{
				if (pin.Label.Length >= 4 && !pin.Label.StartsWith("Boss", StringComparison.OrdinalIgnoreCase)
					&& !pin.Label.StartsWith("+", StringComparison.Ordinal)
					&& FuzzyAreaMatch(txt, pin.Label))
				{
					foundPins.Add((pin, new PointF(nx, ny)));
					break;
				}
			}
		}

		if (foundEntrance == null && foundPins.Count == 0)
		{
			return null;
		}

		LayoutVariant? fallbackVar = zone.Variants.Count > 0 ? zone.Variants[0] : null;
		(PointF refEnt, PointF refCentroid)? seedVec = activeSeed != null
			? ExtractSeedVector(activeSeed, fallbackVar)
			: (fallbackVar != null ? (new PointF(fallbackVar.EntranceX, fallbackVar.EntranceY), new PointF(0.5f, 0.5f)) : null);
		if (!seedVec.HasValue) return null;

		PointF seedEnt = seedVec.Value.refEnt;
		PointF seedMid = seedVec.Value.refCentroid;

		// Build observed directional vector(s) on the Tab map:
		// Primary: Entrance -> (matched Pin if present, else player at screen center 0.5, 0.5)
		float obsDx = 0f, obsDy = 0f;
		bool hasPrimaryVec = false;
		if (foundEntrance.HasValue)
		{
			PointF target = foundPins.Count > 0 ? foundPins[0].ScreenNorm : new PointF(0.5f, 0.5f);
			obsDx = target.X - foundEntrance.Value.X;
			obsDy = target.Y - foundEntrance.Value.Y;
			float len = MathF.Sqrt(obsDx * obsDx + obsDy * obsDy);
			if (len >= 0.05f)
			{
				obsDx /= len;
				obsDy /= len;
				hasPrimaryVec = true;
			}
		}
		else if (foundPins.Count > 0)
		{
			// Only an exit/landmark label was visible on the Tab map: player (center) -> that landmark
			obsDx = foundPins[0].ScreenNorm.X - 0.5f;
			obsDy = foundPins[0].ScreenNorm.Y - 0.5f;
			float len = MathF.Sqrt(obsDx * obsDx + obsDy * obsDy);
			if (len >= 0.05f)
			{
				obsDx /= len;
				obsDy /= len;
				hasPrimaryVec = true;
			}
		}

		if (!hasPrimaryVec) return null;

		LayoutOrientation best = new LayoutOrientation(0, 0, false, false, -10f);
		// Only test mirror flips when we have 2+ distinct landmarks (e.g. Entrance + Exit) that uniquely fix handedness
		int maxFlip = (foundEntrance.HasValue && foundPins.Count > 0) ? 2 : 1;

		for (int rot = 0; rot < 4; rot++)
		{
			for (int fh = 0; fh < maxFlip; fh++)
			{
				bool flipH = fh == 1;
				PointF ePt = LayoutCompassForm.IsoTransform(seedEnt.X, seedEnt.Y, rot, flipH, false);
				PointF cPt = LayoutCompassForm.IsoTransform(seedMid.X, seedMid.Y, rot, flipH, false);

				float vx, vy;
				if (foundEntrance.HasValue && foundPins.Count > 0)
				{
					PointF pPt = LayoutCompassForm.IsoTransform(foundPins[0].Pin.X, foundPins[0].Pin.Y, rot, flipH, false);
					vx = pPt.X - ePt.X;
					vy = pPt.Y - ePt.Y;
				}
				else if (foundEntrance.HasValue)
				{
					vx = cPt.X - ePt.X;
					vy = cPt.Y - ePt.Y;
				}
				else
				{
					PointF pPt = LayoutCompassForm.IsoTransform(foundPins[0].Pin.X, foundPins[0].Pin.Y, rot, flipH, false);
					vx = pPt.X - cPt.X;
					vy = pPt.Y - cPt.Y;
				}

				float vLen = MathF.Sqrt(vx * vx + vy * vy);
				if (vLen < 0.01f) continue;
				vx /= vLen;
				vy /= vLen;

				float score = vx * obsDx + vy * obsDy;
				if (!flipH) score += 0.04f;
				if (score > best.Confidence)
				{
					best = new LayoutOrientation(0, rot, flipH, false, score);
				}
			}
		}

		return best.Confidence >= 0.55f ? best : null;
	}

	private static bool FuzzyAreaMatch(string ocrText, string target)
	{
		string a = CleanAlpha(ocrText);
		string b = CleanAlpha(target);
		if (a.Length < 4 || b.Length < 4) return false;
		if (a.Contains(b, StringComparison.OrdinalIgnoreCase) || b.Contains(a, StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		string[] bWords = b.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length >= 4 && !string.Equals(w, "the", StringComparison.OrdinalIgnoreCase)).ToArray();
		if (bWords.Length == 0) return false;
		int hits = bWords.Count(w => a.Contains(w, StringComparison.OrdinalIgnoreCase));
		return hits >= Math.Max(1, (bWords.Length + 1) / 2) && (bWords.Length > 1 || bWords[0].Length >= 5);
	}

	private static string CleanAlpha(string s)
	{
		char[] buf = new char[s.Length];
		int n = 0;
		foreach (char ch in s)
		{
			if (char.IsLetter(ch) || ch == ' ') buf[n++] = char.ToLowerInvariant(ch);
		}
		return new string(buf, 0, n).Trim();
	}

	public static LayoutOrientation? Detect(
		Rectangle screenBounds,
		ZoneLayoutData zone,
		Rectangle? excludeOverlay = null,
		VectorLayoutSeed? activeSeed = null)
	{
		if ((zone.Variants.Count == 0 && activeSeed == null) || screenBounds.Width < 640 || screenBounds.Height < 480)
		{
			return null;
		}

		// 1. Try top-right corner minimap first
		int mw = (int)(screenBounds.Width * 0.165);
		int mh = (int)(screenBounds.Height * 0.21);
		int mx = screenBounds.Right - mw - (int)(screenBounds.Width * 0.012);
		int my = screenBounds.Top + (int)(screenBounds.Height * 0.045);
		Rectangle cornerRect = new Rectangle(mx, my, Math.Max(64, mw), Math.Max(64, mh));

		using (Bitmap cornerBmp = OcrEngineService.CaptureRegion(cornerRect))
		{
			if (HasCornerMinimapBox(cornerBmp))
			{
				LayoutOrientation? cornerMatch = DetectFromBitmap(cornerBmp, zone, isTabOverlay: false, excludeLocal: Rectangle.Empty, activeSeed);
				if (cornerMatch != null)
				{
					return cornerMatch;
				}
			}
		}

		// 2. Fallback: full-screen Tab overlay map (central playfield, excluding bottom HUD & top-right FPS graph)
		int tx = screenBounds.Left + (int)(screenBounds.Width * 0.08);
		int ty = screenBounds.Top + (int)(screenBounds.Height * 0.04);
		int tw = (int)(screenBounds.Width * 0.84);
		int th = (int)(screenBounds.Height * 0.80);
		Rectangle tabRect = new Rectangle(tx, ty, Math.Max(200, tw), Math.Max(200, th));

		Rectangle localExclude = Rectangle.Empty;
		if (excludeOverlay.HasValue && !excludeOverlay.Value.IsEmpty)
		{
			Rectangle inter = Rectangle.Intersect(tabRect, excludeOverlay.Value);
			if (!inter.IsEmpty)
			{
				localExclude = new Rectangle(inter.X - tabRect.X, inter.Y - tabRect.Y, inter.Width, inter.Height);
			}
		}

		using Bitmap tabBmp = OcrEngineService.CaptureRegion(tabRect);
		return DetectFromBitmap(tabBmp, zone, isTabOverlay: true, excludeLocal: localExclude, activeSeed);
	}

	internal static LayoutOrientation? DetectFromBitmap(
		Bitmap bmp,
		ZoneLayoutData zone,
		bool isTabOverlay,
		Rectangle excludeLocal,
		VectorLayoutSeed? activeSeed = null)
	{
		if (bmp.Width < 48 || bmp.Height < 48)
		{
			return null;
		}

		(float[] cyanGrid, List<PointF> doors) = SampleMinimapFeatures(bmp, GridSize, isTabOverlay, excludeLocal);

		int activeCells = 0;
		float sumX = 0f, sumY = 0f, totalW = 0f;
		int minGx = GridSize, maxGx = -1, minGy = GridSize, maxGy = -1;

		for (int gy = 0; gy < GridSize; gy++)
		{
			for (int gx = 0; gx < GridSize; gx++)
			{
				float v = cyanGrid[gy * GridSize + gx];
				if (v < 0.010f) continue;
				activeCells++;
				if (gx < minGx) minGx = gx;
				if (gx > maxGx) maxGx = gx;
				if (gy < minGy) minGy = gy;
				if (gy > maxGy) maxGy = gy;
				float nx = (gx + 0.5f) / GridSize;
				float ny = (gy + 0.5f) / GridSize;
				sumX += nx * v;
				sumY += ny * v;
				totalW += v;
			}
		}

		int minActive = isTabOverlay ? 18 : 10;
		if (activeCells < minActive || totalW < 0.25f)
		{
			return null;
		}

		float spanX = (maxGx - minGx + 1f) / GridSize;
		float spanY = (maxGy - minGy + 1f) / GridSize;
		bool widelyExplored = isTabOverlay && (spanX >= 0.45f || spanY >= 0.45f);

		float meanX = sumX / totalW;
		float meanY = sumY / totalW;
		float covXX = 0f, covYY = 0f, covXY = 0f;
		for (int gy = 0; gy < GridSize; gy++)
		{
			for (int gx = 0; gx < GridSize; gx++)
			{
				float v = cyanGrid[gy * GridSize + gx];
				if (v < 0.010f) continue;
				float dx = ((gx + 0.5f) / GridSize) - meanX;
				float dy = ((gy + 0.5f) / GridSize) - meanY;
				covXX += v * dx * dx;
				covYY += v * dy * dy;
				covXY += v * dx * dy;
			}
		}
		covXX /= totalW;
		covYY /= totalW;
		covXY /= totalW;

		float axisAngle = 0.5f * MathF.Atan2(2f * covXY, covXX - covYY);
		float axisDx = MathF.Cos(axisAngle);
		float axisDy = MathF.Sin(axisAngle);
		float trace = covXX + covYY;
		float diff = MathF.Sqrt((covXX - covYY) * (covXX - covYY) + 4f * covXY * covXY);
		float anisotropy = trace > 1e-5f ? Math.Clamp(diff / trace, 0f, 1f) : 0f;

		// On PoE's corner minimap (and fresh Tab entry), dense wall pixels cluster behind the player
		// (the closed entrance alcove + already-walked entry trail), while open/unexplored zone interior
		// lies in the opposite direction away from the wall centroid!
		float openDx = -(meanX - 0.5f);
		float openDy = -(meanY - 0.5f);
		float openLen = MathF.Sqrt(openDx * openDx + openDy * openDy);
		if (openLen > 0.02f)
		{
			openDx /= openLen;
			openDy /= openLen;
		}
		else
		{
			openDx = 0f;
			openDy = 0f;
		}

		(PointF refEntrance, PointF refInterior)? seedVec = activeSeed != null
			? ExtractSeedVector(activeSeed, zone.Variants.Count > 0 ? zone.Variants[0] : null)
			: null;

		float boxX0 = minGx / (float)GridSize;
		float boxY0 = minGy / (float)GridSize;
		float boxW = Math.Max(0.15f, spanX);
		float boxH = Math.Max(0.15f, spanY);

		LayoutOrientation best = new LayoutOrientation(0, 0, false, false, -10f);
		float secondBest = -10f;

		int variantCount = seedVec.HasValue ? 1 : zone.Variants.Count;
		for (int vi = 0; vi < variantCount; vi++)
		{
			float entX, entY, targetX, targetY;
			IReadOnlyList<LayoutMarker> markers;
			if (seedVec.HasValue && activeSeed != null)
			{
				entX = seedVec.Value.refEntrance.X;
				entY = seedVec.Value.refEntrance.Y;
				targetX = seedVec.Value.refInterior.X;
				targetY = seedVec.Value.refInterior.Y;
				markers = activeSeed.Pins;
			}
			else if (vi < zone.Variants.Count)
			{
				LayoutVariant variant = zone.Variants[vi];
				entX = variant.EntranceX;
				entY = variant.EntranceY;
				targetX = 0.5f;
				targetY = 0.5f;
				if (variant.Markers.Count > 0)
				{
					float mxAvg = 0f, myAvg = 0f;
					foreach (LayoutMarker m in variant.Markers) { mxAvg += m.X; myAvg += m.Y; }
					targetX = mxAvg / variant.Markers.Count;
					targetY = myAvg / variant.Markers.Count;
				}
				markers = variant.Markers;
			}
			else
			{
				continue;
			}

			// Only test mirror flips when widely explored (2D silhouette + doors can distinguish mirror);
			// for corner minimap / fresh-entry 1D corridor vector, pure 90-degree isometric rotations avoid mirror ties!
			int maxFlip = widelyExplored ? 2 : 1;
			for (int rot = 0; rot < 4; rot++)
			{
				for (int fh = 0; fh < maxFlip; fh++)
				{
					bool flipH = fh == 1;
					PointF ePt = LayoutCompassForm.IsoTransform(entX, entY, rot, flipH, false);
					PointF tPt = LayoutCompassForm.IsoTransform(targetX, targetY, rot, flipH, false);
					float vx = tPt.X - ePt.X;
					float vy = tPt.Y - ePt.Y;
					float vLen = MathF.Sqrt(vx * vx + vy * vy);
					if (vLen < 0.01f) continue;
					vx /= vLen;
					vy /= vLen;

					float score = 0f;

					if (widelyExplored)
					{
						if (anisotropy >= 0.18f)
						{
							float axisAlign = MathF.Abs(vx * axisDx + vy * axisDy);
							score += (axisAlign * 2f - 1f) * (0.45f + 0.35f * anisotropy);
						}

						float densitySum = SampleGridNeighborhood(cyanGrid, boxX0 + ePt.X * boxW, boxY0 + ePt.Y * boxH);
						int densityCount = 1;
						foreach (LayoutMarker m in markers)
						{
							PointF mp = LayoutCompassForm.IsoTransform(m.X, m.Y, rot, flipH, false);
							densitySum += SampleGridNeighborhood(cyanGrid, boxX0 + mp.X * boxW, boxY0 + mp.Y * boxH);
							densityCount++;
						}
						score += (densitySum / densityCount) * 1.4f;

						if (doors.Count > 0)
						{
							float doorScore = 0f;
							foreach (PointF d in doors)
							{
								float dnx = Math.Clamp((d.X - boxX0) / boxW, 0f, 1f);
								float dny = Math.Clamp((d.Y - boxY0) / boxH, 0f, 1f);
								float minDist = Dist(dnx, dny, ePt.X, ePt.Y);
								foreach (LayoutMarker m in markers)
								{
									PointF mp = LayoutCompassForm.IsoTransform(m.X, m.Y, rot, flipH, false);
									float md = Dist(dnx, dny, mp.X, mp.Y);
									if (md < minDist) minDist = md;
								}
								doorScore += Math.Max(0f, 0.45f - minDist);
							}
							score += (doorScore / doors.Count) * 2.2f;
						}
					}
					else
					{
						if (openLen >= 0.05f)
						{
							score += (vx * openDx + vy * openDy) * 0.90f;
						}
						if (anisotropy >= 0.20f)
						{
							float axisAlign = MathF.Abs(vx * axisDx + vy * axisDy);
							score += (axisAlign * 2f - 1f) * 0.25f;
						}
					}

					float tieBonus = (rot == 0 && !flipH && vi == 0) ? 0.05f : (!flipH ? 0.015f : 0f);
					score += tieBonus;

					if (score > best.Confidence)
					{
						secondBest = best.Confidence;
						best = new LayoutOrientation(vi, rot, flipH, false, score);
					}
					else if (score > secondBest)
					{
						secondBest = score;
					}
				}
			}
		}

		float minConf = widelyExplored ? 0.45f : 0.50f;
		float minMargin = 0.06f;
		if (best.Confidence < minConf || (best.Confidence - secondBest) < minMargin)
		{
			return null;
		}
		return best;
	}

	private static (PointF Entrance, PointF Interior)? ExtractSeedVector(VectorLayoutSeed seed, LayoutVariant? fallbackVariant)
	{
		if (seed.Outers.Count == 0) return null;
		float sumX = 0f, sumY = 0f;
		int n = 0;
		foreach (PointF[] poly in seed.Outers)
		{
			foreach (PointF p in poly)
			{
				sumX += p.X;
				sumY += p.Y;
				n++;
			}
		}
		if (n < 3) return null;
		PointF centroid = new PointF(sumX / n, sumY / n);
		PointF? resolvedEnt = LayoutCompassForm.ResolveSeedEntrance(seed, fallbackVariant);
		if (!resolvedEnt.HasValue) return null;
		PointF ent = resolvedEnt.Value;
		if (Dist(ent.X, ent.Y, centroid.X, centroid.Y) < 0.06f) return null;
		return (ent, centroid);
	}

	private static unsafe bool HasCornerMinimapBox(Bitmap bmp)
	{
		int w = bmp.Width;
		int h = bmp.Height;
		BitmapData data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
		try
		{
			byte* basePtr = (byte*)data.Scan0;
			int stride = data.Stride;
			int wallCount = 0;
			int darkCount = 0;
			int samples = 0;
			for (int y = 0; y < h; y += 3)
			{
				byte* row = basePtr + y * stride;
				for (int x = 0; x < w; x += 3)
				{
					int idx = x * 4;
					int b = row[idx];
					int g = row[idx + 1];
					int r = row[idx + 2];
					samples++;
					if (IsMinimapWall(r, g, b, isTabOverlay: false)) wallCount++;
					if (r < 55 && g < 55 && b < 65) darkCount++;
				}
			}
			float ratio = samples > 0 ? (float)wallCount / samples : 0f;
			float darkRatio = samples > 0 ? (float)darkCount / samples : 0f;
			return wallCount >= 18 && ratio >= 0.004f && ratio <= 0.40f && darkRatio >= 0.12f;
		}
		finally
		{
			bmp.UnlockBits(data);
		}
	}

	private static bool IsMinimapWall(int r, int g, int b, bool isTabOverlay)
	{
		if (isTabOverlay)
		{
			return b >= 115 && g >= 100 && (b - r) >= 22 && (g - r) >= 8 && r <= 185;
		}
		return b >= 118 && g >= 105 && (b - r) >= 12 && r <= 205;
	}

	private static bool IsDoorwayOrange(int r, int g, int b)
		=> r >= 185 && g >= 55 && g <= 155 && b <= 65 && (r - g) >= 45;

	private static unsafe (float[] CyanGrid, List<PointF> Doors) SampleMinimapFeatures(
		Bitmap bmp, int gridSize, bool isTabOverlay, Rectangle excludeLocal)
	{
		float[] grid = new float[gridSize * gridSize];
		int[] orangeGrid = new int[gridSize * gridSize];
		int w = bmp.Width;
		int h = bmp.Height;
		int fpsLeft = isTabOverlay ? (int)(w * 0.80f) : w;
		int fpsBottom = isTabOverlay ? (int)(h * 0.24f) : 0;

		BitmapData data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
		try
		{
			byte* basePtr = (byte*)data.Scan0;
			int stride = data.Stride;

			for (int gy = 0; gy < gridSize; gy++)
			{
				int y0 = gy * h / gridSize;
				int y1 = Math.Min(h, (gy + 1) * h / gridSize);
				for (int gx = 0; gx < gridSize; gx++)
				{
					int x0 = gx * w / gridSize;
					int x1 = Math.Min(w, (gx + 1) * w / gridSize);
					int wallHits = 0;
					int orangeHits = 0;
					int samples = 0;

					for (int y = y0; y < y1; y += 2)
					{
						byte* row = basePtr + y * stride;
						for (int x = x0; x < x1; x += 2)
						{
							if (x >= fpsLeft && y <= fpsBottom) continue;
							if (!excludeLocal.IsEmpty && excludeLocal.Contains(x, y)) continue;
							int idx = x * 4;
							int b = row[idx];
							int gCol = row[idx + 1];
							int r = row[idx + 2];
							samples++;
							if (IsMinimapWall(r, gCol, b, isTabOverlay)) wallHits++;
							else if (IsDoorwayOrange(r, gCol, b)) orangeHits++;
						}
					}
					int cellIdx = gy * gridSize + gx;
					grid[cellIdx] = samples > 0 ? (float)wallHits / samples : 0f;
					orangeGrid[cellIdx] = orangeHits;
				}
			}
		}
		finally
		{
			bmp.UnlockBits(data);
		}

		List<PointF> doors = new List<PointF>();
		for (int gy = 0; gy < gridSize; gy++)
		{
			for (int gx = 0; gx < gridSize; gx++)
			{
				int hits = orangeGrid[gy * gridSize + gx];
				if (hits >= 4 && hits <= 45)
				{
					float nearWall = SampleGridNeighborhood(grid, (gx + 0.5f) / gridSize, (gy + 0.5f) / gridSize);
					if (nearWall >= 0.015f)
					{
						doors.Add(new PointF((gx + 0.5f) / gridSize, (gy + 0.5f) / gridSize));
					}
				}
			}
		}
		return (grid, doors);
	}

	private static float SampleGridNeighborhood(float[] grid, float nx, float ny)
	{
		int cx = Math.Clamp((int)(nx * GridSize), 0, GridSize - 1);
		int cy = Math.Clamp((int)(ny * GridSize), 0, GridSize - 1);
		float sum = 0f;
		int count = 0;
		for (int dy = -1; dy <= 1; dy++)
		{
			int y = cy + dy;
			if (y < 0 || y >= GridSize) continue;
			for (int dx = -1; dx <= 1; dx++)
			{
				int x = cx + dx;
				if (x < 0 || x >= GridSize) continue;
				sum += grid[y * GridSize + x];
				count++;
			}
		}
		return count > 0 ? sum / count : 0f;
	}

	private static float Dist(float x1, float y1, float x2, float y2)
	{
		float dx = x1 - x2;
		float dy = y1 - y2;
		return MathF.Sqrt(dx * dx + dy * dy);
	}
}
