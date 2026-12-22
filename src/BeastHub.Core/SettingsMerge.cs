namespace BeastHub.Core;

public static class SettingsMerge
{
    // Hidden fields must never leak from an offline profile to the device.
    public static MouseSettings Combine(MouseSettings baseline, MouseSettings desired, Features selected)
    {
        bool Has(Features f) => selected.HasFlag(f);
        return new(
            Has(Features.Dpi) ? desired.Stages : baseline.Stages,
            Has(Features.Dpi) ? desired.ActiveStage : baseline.ActiveStage,
            Has(Features.Polling) ? desired.PollingRate : baseline.PollingRate,
            Has(Features.MotionSync) ? desired.MotionSync : baseline.MotionSync,
            Has(Features.Debounce) ? desired.DebounceMs : baseline.DebounceMs,
            Has(Features.LiftOff) ? desired.LiftOffMm : baseline.LiftOffMm,
            Has(Features.Ripple) ? desired.Ripple : baseline.Ripple,
            Has(Features.AngleSnap) ? desired.AngleSnap : baseline.AngleSnap,
            Has(Features.Sleep) ? desired.SleepMinutes : baseline.SleepMinutes,
            Has(Features.HighPerformance) ? desired.HighPerformance : baseline.HighPerformance,
            Has(Features.Buttons) ? desired.Buttons : baseline.Buttons,
            Has(Features.Dpi) ? desired.YStages : baseline.YStages,
            Has(Features.DpiColors) ? desired.DpiColors ?? baseline.DpiColors : baseline.DpiColors);
    }

    public static Features Differences(MouseSettings a, MouseSettings b)
    {
        Features changes = Features.None;
        if (!(a.DpiColors ?? []).SequenceEqual(b.DpiColors ?? [])) changes |= Features.DpiColors;
        if (a.ActiveStage != b.ActiveStage || (a.YStages == null) != (b.YStages == null) || !a.Stages.SequenceEqual(b.Stages) ||
            !(a.YStages ?? a.Stages).SequenceEqual(b.YStages ?? b.Stages)) changes |= Features.Dpi;
        if (a.PollingRate != b.PollingRate) changes |= Features.Polling;
        if (a.MotionSync != b.MotionSync) changes |= Features.MotionSync;
        if (a.DebounceMs != b.DebounceMs) changes |= Features.Debounce;
        if (a.LiftOffMm != b.LiftOffMm) changes |= Features.LiftOff;
        if (a.Ripple != b.Ripple) changes |= Features.Ripple;
        if (a.AngleSnap != b.AngleSnap) changes |= Features.AngleSnap;
        if (a.SleepMinutes != b.SleepMinutes) changes |= Features.Sleep;
        if (a.HighPerformance != b.HighPerformance) changes |= Features.HighPerformance;
        if (!(a.Buttons ?? MouseSettings.StandardButtons).SequenceEqual(b.Buttons ?? MouseSettings.StandardButtons))
            changes |= Features.Buttons;
        return changes;
    }
}
