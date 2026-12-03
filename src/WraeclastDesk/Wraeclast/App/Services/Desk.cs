using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Wraeclast.App.Platform;
using Wraeclast.App.Web;
using Wraeclast.Core;
using Wraeclast.Core.Config;
using Wraeclast.Core.Market;

namespace Wraeclast.App.Services;

internal sealed record CampaignSkip(Game Game, string Id, bool Skipped);

internal static class Desk
{
	public static void Register(Rpc rpc, NinjaClient ninja, SettingsStore settings, Sessions sessions, Action settingsChanged, Action campaignChanged)
	{
		rpc.On("market.leagues", async (Game g) => await ninja.LeaguesAsync(g, CancellationToken.None).ConfigureAwait(continueOnCapturedContext: true));
		rpc.On("market.categories", (Game g) => Task.FromResult((object)NinjaClient.ExchangeCategories(g)));
		rpc.On("market.snapshot", async (MarketQuery q) => await ninja.ExchangeAsync(q.Game, q.League, Category(q), CancellationToken.None).ConfigureAwait(continueOnCapturedContext: true));
		rpc.On("settings.get", () => View(settings));
		rpc.On("settings.update", delegate(SettingsPatch p)
		{
			Apply(settings, p);
			settingsChanged();
			return Task.FromResult((object)View(settings));
		});
		rpc.On("campaign.state", (Game g) => Task.FromResult((object)new
		{
			done = settings.Current.For(g).CampaignDone,
			skipped = settings.Current.For(g).CampaignSkipped,
			goals = settings.Current.For(g).Goals,
			area = sessions.CurrentArea(g),
			hudEnabled = settings.Current.CampaignHud.Enabled,
			zoneHintsEnabled = settings.Current.CampaignHud.ZoneHintsEnabled,
			autoTrackEnabled = settings.Current.CampaignHud.AutoTrackEnabled,
			layoutCompassEnabled = settings.Current.CampaignHud.LayoutCompassEnabled,
			autoPassivesEnabled = settings.Current.CampaignHud.AutoPassivesEnabled,
			hudOpacity = settings.Current.CampaignHud.Opacity,
			hudHotkey = settings.Current.CampaignHud.ToggleHotkey,
			layoutHotkey = settings.Current.CampaignHud.LayoutHotkey,
			passivesHotkey = settings.Current.CampaignHud.PassivesHotkey
		}));
		rpc.On("campaign.toggle", delegate(CampaignToggle t)
		{
			settings.Update(delegate(Settings s)
			{
				GameSettings gs = s.For(t.Game);
				if (t.Done)
				{
					gs.CampaignDone.Add(t.Id);
					gs.CampaignSkipped.Remove(t.Id);
				}
				else
				{
					gs.CampaignDone.Remove(t.Id);
				}
			});
			campaignChanged();
			return Task.FromResult<object>(null!);
		});
		rpc.On("campaign.skip", delegate(CampaignSkip t)
		{
			settings.Update(delegate(Settings s)
			{
				GameSettings gs = s.For(t.Game);
				if (t.Skipped)
				{
					gs.CampaignSkipped.Add(t.Id);
					gs.CampaignDone.Remove(t.Id);
				}
				else
				{
					gs.CampaignSkipped.Remove(t.Id);
				}
			});
			campaignChanged();
			return Task.FromResult<object>(null!);
		});
		rpc.On("campaign.clear", delegate(Game g)
		{
			settings.Update(delegate(Settings s)
			{
				GameSettings gs = s.For(g);
				gs.CampaignDone.Clear();
				gs.CampaignSkipped.Clear();
			});
			campaignChanged();
			return Task.FromResult<object>(null!);
		});
		rpc.On("campaign.goals", delegate(CampaignGoals g)
		{
			List<Goal> goals = (from x in g.Goals.Where((Goal x) => !string.IsNullOrWhiteSpace(x.Text)).Take(200)
				select new Goal
				{
					Text = x.Text.Trim().Substring(0, Math.Min(x.Text.Trim().Length, 300)),
					Done = x.Done
				}).ToList();
			settings.Update(delegate(Settings s)
			{
				s.For(g.Game).Goals = goals;
			});
			return Task.FromResult<object>(null);
		});
	}

	private static string Category(MarketQuery q)
	{
		if (!NinjaClient.ExchangeCategories(q.Game).Contains(q.Category))
		{
			throw new RpcException("bad", "Unknown category");
		}
		return q.Category;
	}

	private static SettingsView View(SettingsStore settings)
	{
		return new SettingsView(settings.Current, Autostart.Enabled, typeof(Desk).Assembly.GetName().Version?.ToString(3) ?? "");
	}

	private static void Apply(SettingsStore settings, SettingsPatch p)
	{
		string[] array = new string[2] { p.Poe1Hotkey, p.Poe2Hotkey };
		foreach (string text in array)
		{
			if (text != null && !HotkeyChord.TryParse(text, out var _))
			{
				throw new RpcException("bad", "Invalid hotkey \"" + text + "\"");
			}
		}
		bool? autostart = p.Autostart;
		if (autostart.HasValue)
		{
			bool valueOrDefault = autostart == true;
			Autostart.Enabled = valueOrDefault;
		}
		settings.Update(delegate(Settings s)
		{
			if (p.Poe1Hotkey != null && HotkeyChord.TryParse(p.Poe1Hotkey, out var chord2))
			{
				s.Poe1.Hotkey = chord2.ToString();
			}
			if (p.Poe2Hotkey != null && HotkeyChord.TryParse(p.Poe2Hotkey, out var chord3))
			{
				s.Poe2.Hotkey = chord3.ToString();
			}
			bool flag;
			switch (p.TradeStatus)
			{
			case "securable":
			case "available":
			case "online":
			case "any":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (flag)
			{
				s.TradeStatus = p.TradeStatus;
			}
			int? defaultPercent = p.DefaultPercent;
			if (defaultPercent.HasValue)
			{
				int valueOrDefault2 = defaultPercent.GetValueOrDefault();
				s.DefaultPercent = Math.Clamp(valueOrDefault2, 50, 100);
			}
			switch (p.PriceUnit)
			{
			case "auto":
			case "chaos":
			case "divine":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (flag)
			{
				s.PriceUnit = p.PriceUnit;
			}
			if (p.OpenMainOnGameStart.HasValue)
			{
				s.OpenMainOnGameStart = p.OpenMainOnGameStart.Value;
			}
		});
	}
}
