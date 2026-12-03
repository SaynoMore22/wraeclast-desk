using Wraeclast.Core.Config;

namespace Wraeclast.App.Services;

internal sealed record SettingsView(Settings Settings, bool Autostart, string Version);
