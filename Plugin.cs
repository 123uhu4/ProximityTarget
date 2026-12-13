using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace ProximityTarget;

public sealed class Plugin : IDalamudPlugin
{
    private const string Cmd = "/ptarget";

    [PluginService] private static IDalamudPluginInterface PluginInterface { get; set; } = null!;
    [PluginService] private static ICommandManager Commands { get; set; } = null!;
    [PluginService] private static IFramework Framework { get; set; } = null!;
    [PluginService] private static IObjectTable Objects { get; set; } = null!;
    [PluginService] private static ITargetManager Targets { get; set; } = null!;
    [PluginService] private static ICondition Condition { get; set; } = null!;
    [PluginService] private static IChatGui Chat { get; set; } = null!;
    [PluginService] private static IClientState ClientState { get; set; } = null!;

    private readonly Configuration config;
    private DateTime nextCheck = DateTime.MinValue;
    private DateTime burstUntil = DateTime.MinValue;   // fast checks right after zoning
    private double nextDelay;                          // seconds until the next check, set by RunCheck
    private DateTime lastTargeted = DateTime.MinValue; // when we last set the target ourselves
    private ulong cachedId;                          // object id of the person once found, for fast lookups
    private bool drawHooked;                         // Draw is only subscribed while the window is open
    private bool handled;                              // true once targeted for this approach
    private string lastName;

    private readonly WindowSystem windowSystem = new("ProximityTarget");
    private readonly ConfigWindow configWindow;

    public Plugin()
    {
        config = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();

        // Migrate older configs to the longer default interval
        if (config.Version < 3)
        {
            config.Version = 3;
            config.CheckIntervalSeconds = 30f;
            PluginInterface.SavePluginConfig(config);
        }

        lastName = config.TargetName;

        configWindow = new ConfigWindow(config, Save, () => RunCheck(true), UnhookDraw);
        windowSystem.AddWindow(configWindow);
        PluginInterface.UiBuilder.OpenConfigUi += ToggleUi;
        PluginInterface.UiBuilder.OpenMainUi += ToggleUi;

        Commands.AddHandler(Cmd, new CommandInfo(OnCommand)
        {
            HelpMessage = "/ptarget (status) | ui | check | set <Firstname Lastname> | clear | on | off | radius <n> | interval <seconds> | retarget [on|off]"
        });

        ClientState.TerritoryChanged += OnTerritoryChanged;
        Framework.Update += OnUpdate;
    }

    // After zoning, other players take a while to load in, so check every second
    // for 30 seconds regardless of the normal interval.
    private void OnTerritoryChanged(uint territory)
    {
        handled = false;
        cachedId = 0;
        nextCheck = DateTime.MinValue;
        burstUntil = DateTime.UtcNow.AddSeconds(30);
    }

    private void OnUpdate(IFramework _)
    {
        if (config.TargetName != lastName)
        {
            lastName = config.TargetName;
            handled = false;
            cachedId = 0;
        }

        if (!config.Enabled || string.IsNullOrWhiteSpace(config.TargetName)) return;

        var now = DateTime.UtcNow;
        if (now < nextCheck) return;

        nextDelay = Math.Max(0.05, config.CheckIntervalSeconds);
        RunCheck(false);
        if (now < burstUntil) nextDelay = Math.Min(nextDelay, 1.0);
        nextCheck = now.AddSeconds(nextDelay);
    }

    // verbose = manual check: ignores the "enabled" throttle and explains what it sees in chat.
    private void RunCheck(bool verbose)
    {
        if (verbose && !config.Enabled) { Say("Plugin is disabled (/ptarget on)."); return; }
        if (string.IsNullOrWhiteSpace(config.TargetName))
        {
            if (verbose) Say("No target name set. Use /ptarget set Firstname Lastname.");
            return;
        }

        var me = Objects.LocalPlayer;
        if (me == null)
        {
            handled = false;
            nextDelay = Math.Min(nextDelay, 1.0);
            if (verbose) Say("Your character isn't loaded yet.");
            return;
        }

        if (!verbose && config.OnlyOutOfCombat && Condition[ConditionFlag.InCombat]) return;

        IPlayerCharacter? found = null;

        // Fast path: look the person up directly by id instead of scanning every object
        if (!verbose && cachedId != 0)
        {
            if (Objects.SearchById(cachedId) is IPlayerCharacter cached && cached.GameObjectId != me.GameObjectId)
                found = cached;
            else
                cachedId = 0;
        }

        var others = verbose ? new List<string>() : null;
        if (found == null)
        {
            foreach (var obj in Objects)
            {
                if (obj is not IPlayerCharacter pc || pc.GameObjectId == me.GameObjectId) continue;
                others?.Add(pc.Name.TextValue);
                if (found == null && pc.Name.TextValue.Equals(config.TargetName, StringComparison.OrdinalIgnoreCase))
                {
                    found = pc;
                    if (!verbose) break;   // nothing else to collect, stop scanning
                }
            }
            cachedId = found?.GameObjectId ?? 0;
        }

        // Squared distance avoids a square root
        var distSq = found != null ? Vector3.DistanceSquared(me.Position, found.Position) : float.MaxValue;
        var inRange = found != null && distSq <= config.Radius * config.Radius;

        // Poll faster while waiting for them to arrive; use the configured interval otherwise
        if (found == null) nextDelay = Math.Min(nextDelay, 2.0);
        else if (!inRange) nextDelay = Math.Min(nextDelay, 0.25);

        if (verbose)
        {
            if (found == null)
            {
                var sample = others!.Count == 0 ? "none" : string.Join(", ", others.GetRange(0, Math.Min(10, others.Count)));
                Say($"'{config.TargetName}' is not loaded. Players loaded around you: {others!.Count} ({sample}). " +
                    "They may be too far away, in another instance, or the name doesn't match exactly.");
            }
            else
            {
                Say($"Found {found.Name.TextValue} at {MathF.Sqrt(distSq):F1}y (radius {config.Radius}y).");
            }
        }

        if (!inRange)
        {
            handled = false;
            return;
        }

        var alreadyTargeted = Targets.Target != null && found != null &&
                              Targets.Target.GameObjectId == found.GameObjectId;

        if (handled)
        {
            if (!config.RetargetWhileInRange)
            {
                if (verbose) Say("Already targeted them for this approach. They need to leave the radius to re-arm " +
                                 "(or turn on 'Keep re-targeting them while in range').");
                return;
            }

            if (alreadyTargeted)
            {
                if (verbose) Say("They're already your current target.");
                return;
            }

            // Re-targeting follows the configured interval, even during the fast post-zone checks
            var sinceLast = (DateTime.UtcNow - lastTargeted).TotalSeconds;
            if (!verbose && sinceLast < config.CheckIntervalSeconds) return;
        }

        if (config.OnlyIfNoTarget && Targets.Target != null)
        {
            if (verbose) Say("Blocked: 'only if no current target' is on and you have a target.");
            return;
        }

        // The cached id could in theory belong to someone else now, so confirm the name before acting
        if (!found!.Name.TextValue.Equals(config.TargetName, StringComparison.OrdinalIgnoreCase))
        {
            cachedId = 0;
            nextDelay = Math.Min(nextDelay, 0.25);
            return;
        }

        var firstTime = !handled;
        Targets.Target = found;
        lastTargeted = DateTime.UtcNow;
        handled = true;
        if (firstTime || verbose) Say($"Targeted {found!.Name.TextValue}.");
    }

    private void OnCommand(string command, string args)
    {
        var parts = args.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var sub = parts.Length > 0 ? parts[0].ToLowerInvariant() : "";
        var rest = parts.Length > 1 ? parts[1] : "";

        switch (sub)
        {
            case "ui":
                ToggleUi();
                break;
            case "check":
                RunCheck(true);
                break;
            case "retarget":
                config.RetargetWhileInRange = rest.Equals("on", StringComparison.OrdinalIgnoreCase)
                    || (rest.Length == 0 && !config.RetargetWhileInRange);
                Say($"Keep re-targeting while in range: {(config.RetargetWhileInRange ? "on" : "off")}.");
                break;
            case "set":
                if (rest.Length == 0) { Say("Usage: /ptarget set Firstname Lastname"); break; }
                config.TargetName = rest;
                handled = false;
                Say($"Now watching for: {rest}");
                break;
            case "clear":
                config.TargetName = "";
                Say("Cleared target name.");
                break;
            case "on":  config.Enabled = true;  Say("Enabled."); break;
            case "off": config.Enabled = false; Say("Disabled."); break;
            case "radius":
                if (float.TryParse(rest, out var r) && r > 0) { config.Radius = r; Say($"Radius set to {r}y."); }
                else Say("Usage: /ptarget radius <yalms>");
                break;
            case "interval":
                if (float.TryParse(rest, out var i) && i >= 0.05f) { config.CheckIntervalSeconds = i; nextCheck = DateTime.MinValue; Say($"Checking every {i}s."); }
                else Say("Usage: /ptarget interval <seconds> (minimum 0.05)");
                break;
            default:
                Say($"Enabled={config.Enabled}, Radius={config.Radius}y, Interval={config.CheckIntervalSeconds}s, Target={(string.IsNullOrEmpty(config.TargetName) ? "(none)" : config.TargetName)}");
                break;
        }

        Save();
    }

    private void Save() => PluginInterface.SavePluginConfig(config);

    private void ToggleUi()
    {
        if (configWindow.IsOpen)
        {
            configWindow.IsOpen = false;   // Draw stays hooked until OnClose fires, then unhooks itself
        }
        else
        {
            HookDraw();
            configWindow.IsOpen = true;
        }
    }

    private void HookDraw()
    {
        if (drawHooked) return;
        PluginInterface.UiBuilder.Draw += windowSystem.Draw;
        drawHooked = true;
    }

    private void UnhookDraw()
    {
        if (!drawHooked) return;
        PluginInterface.UiBuilder.Draw -= windowSystem.Draw;
        drawHooked = false;
    }

    private static void Say(string msg) => Chat.Print($"[ProximityTarget] {msg}");

    public void Dispose()
    {
        Framework.Update -= OnUpdate;
        ClientState.TerritoryChanged -= OnTerritoryChanged;
        UnhookDraw();
        PluginInterface.UiBuilder.OpenConfigUi -= ToggleUi;
        PluginInterface.UiBuilder.OpenMainUi -= ToggleUi;
        windowSystem.RemoveAllWindows();
        Commands.RemoveHandler(Cmd);
    }
}
