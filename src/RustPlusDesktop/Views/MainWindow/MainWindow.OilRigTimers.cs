using System;
using System.Collections.Generic;
using System.Linq;
using RustPlusDesk.Models;
using RustPlusDesk.Services;

namespace RustPlusDesk.Views;

public partial class MainWindow
{
    private void RecordOilRigAlarm(AlarmNotification alarm, string rigLabel)
    {
        var eventTime = alarm.EventTime ?? alarm.Timestamp;
        var profile = _vm?.Selected;

        // Dedup: check if an alarm for this rig on this server was recorded in the last 30s
        var existing = DockOilRigAlarms.FirstOrDefault(n =>
            (alarm.EntityId.HasValue && n.EntityId == alarm.EntityId) ||
            string.Equals(n.Title, rigLabel, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(n.Title, alarm.Title, StringComparison.OrdinalIgnoreCase));

        if (existing != null && Math.Abs((eventTime - existing.Timestamp).TotalSeconds) < 30)
            return;

        string label = rigLabel;
        if (string.IsNullOrWhiteSpace(label))
        {
            label = alarm.Title ?? "Oil Rig";
        }

        // The push's own server, and the selected one only when the push names none. A push from
        // a server behind Facepunch's companion socket has a name but no address; filling in the
        // selected server's address made it look like that server's alarm.
        bool pushNamesServer = !string.IsNullOrWhiteSpace(alarm.Ip) || !string.IsNullOrWhiteSpace(alarm.Server);
        NotificationCenterService.AddNotification(new RustPlusNotification(
            "OilRigAlarm", label, alarm.Message,
            pushNamesServer ? alarm.Ip : profile?.Host,
            pushNamesServer ? alarm.Port : profile?.Port,
            pushNamesServer ? alarm.Server : profile?.Name)
        {
            Timestamp = eventTime,
            EntityId = alarm.EntityId,
            FcmNotificationId = alarm.FcmNotificationId
        });

        string canonicalRig = CanonicalRigName(label, alarm.Title, alarm.Message);
        _monumentWatcher.TriggerExternal(canonicalRig, OilRigCrateMinutes * 60, false);

        RefreshEventDock();
    }

    /// <summary>
    /// How long a hacked crate takes on the selected server: 15 minutes, or what its owner set
    /// for a modded server (right-click the server, Set Custom Modifiers).
    /// </summary>
    private int OilRigCrateMinutes => _vm?.Selected?.OilRigCrateMinutes ?? ServerProfile.VanillaOilRigCrateMinutes;

    internal void RecordOilRigAlarmDirect(string rigName)
    {
        var profile = _vm?.Selected;
        string label = rigName.IndexOf("small", StringComparison.OrdinalIgnoreCase) >= 0
            ? Properties.Resources.UiBadgeSmallOil
            : Properties.Resources.UiBadgeLargeOil;

        var existing = DockOilRigAlarms.FirstOrDefault(n =>
            string.Equals(n.Title, label, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(n.Title, rigName, StringComparison.OrdinalIgnoreCase));

        if (existing != null && Math.Abs((DateTime.UtcNow - existing.Timestamp.ToUniversalTime()).TotalSeconds) < 30)
            return;

        NotificationCenterService.AddNotification(new RustPlusNotification(
            "OilRigAlarm", label, $"{rigName} triggered",
            profile?.Host, profile?.Port, profile?.Name)
        {
            Timestamp = DateTime.UtcNow,
        });

        RefreshEventDock();
    }

    private static string CanonicalRigName(params string?[] candidates)
    {
        foreach (var c in candidates)
        {
            if (string.IsNullOrWhiteSpace(c)) continue;
            if (c.IndexOf("small", StringComparison.OrdinalIgnoreCase) >= 0) return "Small Oil Rig";
            if (c.IndexOf("large", StringComparison.OrdinalIgnoreCase) >= 0) return "Large Oil Rig";
        }
        return "Oil Rig";
    }

    private string GetOilRigKey(RustPlusNotification n)
    {
        if (n.EntityId.HasValue && _vm?.Selected?.Devices != null)
        {
            var targets = OilRigTriggerRegistry.TargetsForProfile(_vm.Selected);
            if (targets.TryGetValue(n.EntityId.Value, out var target))
            {
                if (target == "SmallOilRig") return "Small Oil Rig";
                if (target == "LargeOilRig") return "Large Oil Rig";
            }
        }

        return CanonicalRigName(n.Title, n.Message);
    }

    public IReadOnlyList<RustPlusNotification> DockOilRigAlarms => NotificationCenterService.Notifications
        .Where(n => n.Type == "OilRigAlarm" && _vm?.Selected is { } profile && IsRigAlarmFrom(n, profile))
        .OrderByDescending(n => n.Timestamp)
        .ToList();

    /// <summary>
    /// Whether a recorded rig alarm came from this server: by address where both have one, else
    /// by name. A server behind Facepunch's companion socket has no address of its own (its
    /// Host is a stand-in), so comparing addresses alone never matched its alarms.
    /// </summary>
    private static bool IsRigAlarmFrom(RustPlusNotification n, ServerProfile profile)
    {
        if (!string.IsNullOrWhiteSpace(n.ServerIp) && profile.HasRealAddress
            && n.ServerIp == profile.Host && n.ServerPort == profile.Port)
            return true;

        return !string.IsNullOrWhiteSpace(n.ServerName)
            && string.Equals(CleanServerName(n.ServerName), CleanServerName(profile.Name), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The rigs this server has a trigger for: an enabled rule starting that rig's timer, whose
    /// alarm is still in the device list. A rule left over from last wipe, whose alarm is gone,
    /// does not count.
    /// </summary>
    private Dictionary<uint, string> LiveOilRigTriggers(ServerProfile? profile)
    {
        var live = new Dictionary<uint, string>();
        if (profile == null) return live;

        foreach (var (entityId, target) in OilRigTriggerRegistry.TargetsForProfile(profile))
            if (FindDeviceById(profile.Devices, entityId) != null)
                live[entityId] = target;

        return live;
    }

    /// <summary>
    /// The latest alarm for one rig from one of its current triggers. An alarm that names
    /// another entity came from an earlier trigger (last wipe's) and says nothing about now.
    /// </summary>
    private RustPlusNotification? LatestRigAlarm(IReadOnlyList<RustPlusNotification> alarms,
        string canonicalRigName, IReadOnlyDictionary<uint, string> triggers)
        => alarms.FirstOrDefault(a => GetOilRigKey(a) == canonicalRigName
            && (!a.EntityId.HasValue || triggers.ContainsKey(a.EntityId.Value)));

    private string BuildSingleRigAnswer(string canonicalRigName, string label, RustPlusNotification? alarm)
    {
        var timeLeft = _monumentWatcher.GetActiveEventTimeLeft(canonicalRigName);
        if ((!timeLeft.HasValue || timeLeft.Value <= TimeSpan.Zero) && alarm != null)
        {
            var elapsed = DateTime.UtcNow - alarm.Timestamp.ToUniversalTime();
            if (elapsed.TotalSeconds >= 0 && elapsed.TotalMinutes < OilRigCrateMinutes)
            {
                timeLeft = TimeSpan.FromMinutes(OilRigCrateMinutes) - elapsed;
            }
        }

        if (timeLeft.HasValue && timeLeft.Value > TimeSpan.Zero)
        {
            int minutes = (int)timeLeft.Value.TotalMinutes;
            int seconds = timeLeft.Value.Seconds;
            return string.Format(Properties.Resources.ChatCmdOilRigHackRunning, label, minutes, seconds);
        }

        if (alarm != null)
        {
            // How long ago the crate unlocked, not the trigger's clock time: the PC answering may
            // sit in another time zone than the teammate reading it. The cloud says it the same way.
            var unlockedAgo = DateTime.UtcNow - alarm.Timestamp.ToUniversalTime() - TimeSpan.FromMinutes(OilRigCrateMinutes);
            return string.Format(
                Properties.Resources.GetString("ChatCmdOilRigCrateUnlockedAgo") ?? "{0}: crate unlocked {1} ago",
                label,
                FormatAgo(unlockedAgo < TimeSpan.Zero ? TimeSpan.Zero : unlockedAgo));
        }

        return string.Format(
            Properties.Resources.GetString("ChatCmdOilRigNotTriggered") ?? "{0}: not triggered yet", label);
    }

    /// <summary>
    /// The crate status for each rig this server has a trigger for, and only those: a rig with
    /// no trigger can say nothing current, and an alarm remembered from last wipe made it look
    /// as if it could.
    /// </summary>
    internal string BuildOilRigAlarmAnswer()
    {
        var triggers = LiveOilRigTriggers(_vm?.Selected);
        bool hasSmall = triggers.ContainsValue("SmallOilRig");
        bool hasLarge = triggers.ContainsValue("LargeOilRig");
        if (!hasSmall && !hasLarge)
            return Properties.Resources.GetString("ChatCmdOilRigNoTrigger") ?? "No oil rig trigger set up on this server";

        var alarms = DockOilRigAlarms;
        var parts = new List<string>();
        if (hasSmall)
            parts.Add(BuildSingleRigAnswer("Small Oil Rig", Properties.Resources.UiBadgeSmallOil,
                LatestRigAlarm(alarms, "Small Oil Rig", triggers)));
        if (hasLarge)
            parts.Add(BuildSingleRigAnswer("Large Oil Rig", Properties.Resources.UiBadgeLargeOil,
                LatestRigAlarm(alarms, "Large Oil Rig", triggers)));

        return string.Join(" | ", parts);
    }

    private EventDockItem CreateOilRigDockItem(string key, string name, string canonicalRigName, RustPlusNotification? alarm)
    {
        var timeLeft = _monumentWatcher.GetActiveEventTimeLeft(canonicalRigName);
        bool isActive = false;

        if (timeLeft.HasValue && timeLeft.Value > TimeSpan.Zero)
        {
            isActive = true;
        }
        else if (alarm != null)
        {
            var elapsed = DateTime.UtcNow - alarm.Timestamp.ToUniversalTime();
            if (elapsed.TotalSeconds >= 0 && elapsed.TotalMinutes < 15)
            {
                isActive = true;
            }
        }

        // A countdown while the crate is being hacked, the time it was triggered afterwards.
        var remaining = timeLeft.HasValue && timeLeft.Value > TimeSpan.Zero
            ? timeLeft.Value
            : alarm != null && isActive
                ? TimeSpan.FromMinutes(OilRigCrateMinutes) - (DateTime.UtcNow - alarm.Timestamp.ToUniversalTime())
                : (TimeSpan?)null;
        string timerText = remaining is { } left && left > TimeSpan.Zero
            ? $"{(int)left.TotalMinutes}:{left.Seconds:D2}"
            : alarm != null ? alarm.Timestamp.ToLocalTime().ToString("HH:mm:ss") : "—";
        string toolTip = BuildSingleRigAnswer(canonicalRigName, name, alarm);

        return new EventDockItem
        {
            Key = key,
            Name = name,
            Icon = "pack://application:,,,/Assets/icons/crate.png",
            Active = isActive,
            Trackable = false,
            TimerText = timerText,
            ToolTip = toolTip
        };
    }

    private List<EventDockItem> BuildOilRigAlarmDockItems()
    {
        // The same rigs the chat command reports: those with a trigger on this server.
        var items = new List<EventDockItem>();
        var triggers = LiveOilRigTriggers(_vm?.Selected);
        var alarms = DockOilRigAlarms;

        if (triggers.ContainsValue("SmallOilRig"))
            items.Add(CreateOilRigDockItem("oilrig_small", Properties.Resources.UiBadgeSmallOil, "Small Oil Rig",
                LatestRigAlarm(alarms, "Small Oil Rig", triggers)));
        if (triggers.ContainsValue("LargeOilRig"))
            items.Add(CreateOilRigDockItem("oilrig_large", Properties.Resources.UiBadgeLargeOil, "Large Oil Rig",
                LatestRigAlarm(alarms, "Large Oil Rig", triggers)));

        return items;
    }

    /// <summary>
    /// Bridges the Logic Engine's oil rig timers back into the parts of the app that used to
    /// be fed by Chinook tracking.
    ///
    /// The rule is the same everywhere: an oil rig hack timer only counts as available if a
    /// rule is actually set up to start one. Showing a crate countdown command on a server
    /// where nothing can ever start a countdown is the failure this whole fallback work has
    /// been trying to avoid.
    /// </summary>
    internal static IEnumerable<LogicStep> EnumerateSteps(LogicRule rule)
    {
        foreach (var step in rule.Steps)
        {
            yield return step;

            // Conditional branches are steps too, and a timer inside one is no less real.
            foreach (var nested in step.ConditionalSteps)
                yield return nested;
        }
    }

    /// <summary>True when at least one enabled rule can start an oil rig hack timer.</summary>
    internal bool HasOilRigTimerRule()
    {
        var profile = _vm?.Selected;
        if (profile?.LogicRules == null) return false;

        return profile.LogicRules
            .Where(rule => rule.IsEnabled)
            .SelectMany(EnumerateSteps)
            .Any(step => step.StepType == "StartTimer" && step.IsOilRigTimer);
    }

    /// <summary>
    /// Re-reads the rules and tells the rest of the app whether crate alerts and the crate
    /// countdown command mean anything. Cheap enough to call whenever rules change.
    /// </summary>
    internal void RefreshOilRigTimerCapability()
    {
        // First, so that suppression is right even if one of the UI updates below throws.
        try { RebuildOilRigTriggerRegistry(); }
        catch { }

        try { EventCapabilities.SetOilRigTimers(HasOilRigTimerRule()); }
        catch { }

        try { ApplyOilRigTriggerBadges(); }
        catch { }

        try { ApplyEventDockVisibility(); }
        catch { }
    }

    /// <summary>
    /// The event dock shows Rust's events where the server still sends them, and the oil rig
    /// crates wherever a trigger is set up - which since Rust stopped sending events is the one
    /// thing left in it, so hiding the dock with the events hid the crates too.
    /// </summary>
    internal void ApplyEventDockVisibility()
    {
        if (EventDock == null) return;

        bool events = _shopDataAvailable && !RustApiFeatures.EventsAndShopsRemoved;
        bool rigs = _vm?.Selected != null && HasOilRigTrigger(_vm.Selected);
        EventDock.Visibility = events || rigs ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
        if (rigs) RefreshEventDock();
    }

    /// <summary>
    /// Rebuilds the cross-server trigger registry. Called once the saved profiles are loaded,
    /// before the push listener is hooked, and again whenever rules change.
    /// </summary>
    internal void RebuildOilRigTriggerRegistry() => OilRigTriggerRegistry.Rebuild(_vm?.Servers);

    /// <summary>
    /// Stamps the badge onto the matching devices and clears it everywhere else. Clearing is
    /// the half that matters: a device pulled out of the Logic Engine has to look and behave
    /// like an ordinary alarm again, without the user having to reconnect.
    /// </summary>
    private void ApplyOilRigTriggerBadges()
    {
        var profile = _vm?.Selected;
        if (profile?.Devices == null) return;

        var labels = OilRigTriggerRegistry.ForProfile(profile);
        var targets = OilRigTriggerRegistry.TargetsForProfile(profile);
        var hints = OilRigTriggerRegistry.AlarmTextHintsForProfile(profile);

        bool changed = false;

        void Walk(IEnumerable<SmartDevice> devices)
        {
            foreach (var device in devices)
            {
                device.OilRigBadge = labels.TryGetValue(device.EntityId, out var label) ? label : null;

                string? target = targets.TryGetValue(device.EntityId, out var t) ? t : null;
                if (device.OilRigTriggerTarget != target)
                {
                    device.OilRigTriggerTarget = target;
                    changed = true;
                }

                string? hint = hints.TryGetValue(device.EntityId, out var h) ? h : null;
                if (device.OilRigAlarmTextHint != hint)
                {
                    device.OilRigAlarmTextHint = hint;
                    // Only reaches the cloud while no real title is known.
                    if (string.IsNullOrWhiteSpace(device.InGameAlarmTitle)) changed = true;
                }

                if (device.Children != null) Walk(device.Children);
            }
        }

        Walk(profile.Devices);

        // The worker only learns about rig triggers through the device sync, so a rule change
        // has to reach the cloud now rather than at the next routine upload — otherwise a
        // freshly configured trigger still rings the phone as a raid.
        if (changed) _ = UploadDevicesSnapshotForCurrentServerAsync();
    }


}
