using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;

namespace ProximityTarget;

public sealed class ConfigWindow : Window
{
    private readonly Configuration config;
    private readonly Action save;
    private readonly Action checkNow;
    private readonly Action onClosed;
    private string nameBuffer;

    public ConfigWindow(Configuration config, Action save, Action checkNow, Action onClosed)
        : base("Proximity Target##ProximityTargetConfig")
    {
        this.config = config;
        this.save = save;
        this.checkNow = checkNow;
        this.onClosed = onClosed;
        nameBuffer = config.TargetName;

        Size = new Vector2(400, 350);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public override void OnClose() => onClosed();

    public override void OnOpen()
    {
        // Pick up changes made through /ptarget commands
        nameBuffer = config.TargetName;
    }

    public override void Draw()
    {
        var enabled = config.Enabled;
        if (ImGui.Checkbox("Enabled", ref enabled))
        {
            config.Enabled = enabled;
            save();
        }

        ImGui.Spacing();
        ImGui.TextUnformatted("Target character name");
        ImGui.SetNextItemWidth(-1);
        ImGui.InputText("##targetName", ref nameBuffer, 64);
        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            config.TargetName = nameBuffer.Trim();
            save();
        }
        ImGui.TextDisabled("Full name, e.g. Firstname Lastname. Press Enter or click away to apply.");

        ImGui.Spacing();
        var radius = config.Radius;
        ImGui.SetNextItemWidth(-1);
        if (ImGui.SliderFloat("##radius", ref radius, 1f, 100f, "Radius: %.0f yalms"))
        {
            config.Radius = radius;
        }
        if (ImGui.IsItemDeactivatedAfterEdit())
            save();

        ImGui.Spacing();
        var interval = config.CheckIntervalSeconds;
        ImGui.SetNextItemWidth(-1);
        if (ImGui.SliderFloat("##interval", ref interval, 0.1f, 120f, "Re-target every: %.1f seconds"))
        {
            config.CheckIntervalSeconds = interval;
        }
        if (ImGui.IsItemDeactivatedAfterEdit())
            save();

        ImGui.Spacing();
        var onlyNoTarget = config.OnlyIfNoTarget;
        if (ImGui.Checkbox("Only if I have no current target", ref onlyNoTarget))
        {
            config.OnlyIfNoTarget = onlyNoTarget;
            save();
        }

        var retarget = config.RetargetWhileInRange;
        if (ImGui.Checkbox("Keep re-targeting them while in range", ref retarget))
        {
            config.RetargetWhileInRange = retarget;
            save();
        }

        var outOfCombat = config.OnlyOutOfCombat;
        if (ImGui.Checkbox("Only when out of combat", ref outOfCombat))
        {
            config.OnlyOutOfCombat = outOfCombat;
            save();
        }

        ImGui.Spacing();
        if (ImGui.Button("Check now"))
            checkNow();
        ImGui.SameLine();
        ImGui.TextDisabled("Runs a check and reports what it sees in chat.");
    }
}
