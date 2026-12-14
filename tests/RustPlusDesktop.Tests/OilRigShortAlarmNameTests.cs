using System.Collections.ObjectModel;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RustPlusDesk.Models;
using RustPlusDesk.Services;

namespace RustPlusDesktop.Tests;

/// <summary>
/// A rig alarm the player named "d" was announced by the cloud but unknown to the app: its push
/// came without an entity ID, and names under three characters were not matched.
/// </summary>
[TestClass]
public class OilRigShortAlarmNameTests
{
    private static ServerProfile ProfileWithRigAlarm(string hint)
    {
        var step = new LogicStep { StepType = "StartTimer", TimerTarget = "SmallOilRig", AlarmTextHint = hint };
        var rule = new LogicRule
        {
            IsEnabled = true,
            TriggerType = "SmartAlarm",
            TriggerEntityId = 4242,
            Steps = new ObservableCollection<LogicStep> { step },
        };
        return new ServerProfile { LogicRules = new() { rule } };
    }

    [TestCleanup]
    public void Reset() => OilRigTriggerRegistry.Rebuild(null);

    [TestMethod]
    public void A_one_letter_rig_alarm_is_recognised_without_its_entity_id()
    {
        OilRigTriggerRegistry.Rebuild(new[] { ProfileWithRigAlarm("d") });

        Assert.IsNotNull(OilRigTriggerRegistry.Lookup(null, "d", "Oil Rig Triggered"));
    }

    [TestMethod]
    public void The_games_default_alarm_texts_still_never_match()
    {
        OilRigTriggerRegistry.Rebuild(new[] { ProfileWithRigAlarm("Alarm") });

        Assert.IsNull(OilRigTriggerRegistry.Lookup(null, "Alarm", "Your base is under attack!"));
    }

    [TestMethod]
    public void A_short_name_matches_only_exactly()
    {
        OilRigTriggerRegistry.Rebuild(new[] { ProfileWithRigAlarm("d") });

        Assert.IsNull(OilRigTriggerRegistry.Lookup(null, "dd", "Raid"));
    }
}
