using System;
using System.Globalization;
using System.Text;

namespace ServerMode.Core
{
    public static class ActivityDescriber
    {
        public const string Arrow = " → ";

        public static ActivityEntry? Describe(OperationResult result, DateTime nowUtc)
        {
            int failed = result.FailedCount;
            string? technical = result.Technical.Count > 0 ? string.Join("\n", result.Technical) : null;
            var details = new StringBuilder();

            switch (result.Kind)
            {
                case OperationKind.TurnOn:
                case OperationKind.Reapply:
                case OperationKind.FollowPlan:
                case OperationKind.StartWorkOnBattery:
                case OperationKind.Resume when result.IsOnAfter:
                    AppendApplyLines(result, details);
                    break;
                default:
                    AppendRestoreLines(result, details);
                    break;
            }

            AppendProblems(result, details);
            string text = details.ToString().TrimEnd();
            string? body = text.Length > 0 ? text : null;

            switch (result.Kind)
            {
                case OperationKind.TurnOn:
                    if (!result.IsOnAfter)
                    {
                        return new ActivityEntry(nowUtc, ActivityKind.Error, "Server Mode could not be turned on", body, technical);
                    }

                    return result.HasProblems
                        ? new ActivityEntry(nowUtc, ActivityKind.Warning,
                            failed > 0 ? $"Server Mode is on, but {Settings(failed, "was", "were")} not changed" : "Server Mode is on, with a problem",
                            body, technical)
                        : new ActivityEntry(nowUtc, ActivityKind.Success, "Server Mode turned on", body, technical);

                case OperationKind.TurnOff:
                    if (result.PendingAfter > 0)
                    {
                        return new ActivityEntry(nowUtc, ActivityKind.Warning,
                            $"Server Mode is off, but {Settings(result.PendingAfter, "wasn't", "weren't")} restored",
                            body + "\nUse Try again, or restart the PC and Server Mode retries automatically.", technical);
                    }

                    return result.HasProblems
                        ? new ActivityEntry(nowUtc, ActivityKind.Warning, "Server Mode turned off with a problem", body, technical)
                        : new ActivityEntry(nowUtc, ActivityKind.Success, "Server Mode turned off, all settings restored", body, technical);

                case OperationKind.StartWorkOnBattery:
                    if (!result.IsOnAfter)
                    {
                        return null;
                    }

                    return result.HasProblems
                        ? new ActivityEntry(nowUtc, ActivityKind.Warning, "Work on battery is on, with a problem", body, technical)
                        : new ActivityEntry(nowUtc, ActivityKind.Warning, "Work on battery turned on", body, technical);

                case OperationKind.StopWorkOnBattery:
                    if (result.PendingAfter > 0)
                    {
                        return new ActivityEntry(nowUtc, ActivityKind.Warning,
                            $"Work on battery is off, but {Settings(result.PendingAfter, "wasn't", "weren't")} restored",
                            body + "\nUse Try again, or restart the PC and Server Mode retries automatically.", technical);
                    }

                    return result.HasProblems
                        ? new ActivityEntry(nowUtc, ActivityKind.Warning, "Work on battery turned off with a problem", body, technical)
                        : new ActivityEntry(nowUtc, ActivityKind.Success, "Work on battery turned off, battery settings restored", body, technical);

                case OperationKind.RetryRestore:
                    if (result.Changes.Count == 0 && !result.HasProblems)
                    {
                        return null;
                    }

                    return result.PendingAfter > 0
                        ? new ActivityEntry(nowUtc, ActivityKind.Warning, $"Still could not restore {Settings(result.PendingAfter)}", body, technical)
                        : new ActivityEntry(nowUtc, ActivityKind.Success, "Remaining settings restored", body, technical);

                case OperationKind.FollowPlan:
                    if (!result.Any(ChangeStatus.Applied) && !result.HasProblems)
                    {
                        return null;
                    }

                    return new ActivityEntry(nowUtc, result.HasProblems ? ActivityKind.Warning : ActivityKind.Info,
                        "Power plan changed, Server Mode settings applied to it", body, technical);

                case OperationKind.Reapply:
                    return new ActivityEntry(nowUtc, result.HasProblems ? ActivityKind.Warning : ActivityKind.Success,
                        result.HasProblems ? "Some settings could not be set again" : "Server Mode settings set again", body, technical);

                case OperationKind.Resume:
                    if (result.IsOnAfter)
                    {
                        return new ActivityEntry(nowUtc, result.HasProblems ? ActivityKind.Warning : ActivityKind.Info,
                            "Server Mode resumed after the app started", body, technical);
                    }

                    if (result.Changes.Count == 0 && !result.HasProblems)
                    {
                        return null;
                    }

                    return result.PendingAfter > 0
                        ? new ActivityEntry(nowUtc, ActivityKind.Warning, $"{Capitalize(Settings(result.PendingAfter))} still not restored", body, technical)
                        : new ActivityEntry(nowUtc, ActivityKind.Success, "Finished restoring settings from last time", body, technical);

                default:
                    throw new ArgumentOutOfRangeException(nameof(result));
            }
        }

        public static string DescribeChange(PowerSettingDefinition setting, uint from, uint to, string? label = null) =>
            (label ?? setting.Name) + ": " + ValueFormatter.Format(setting, from) + Arrow + ValueFormatter.Format(setting, to);

        private static void AppendApplyLines(OperationResult result, StringBuilder details)
        {
            string? plan = null;
            foreach (ChangeRecord change in result.Changes)
            {
                if (plan != change.SchemeName)
                {
                    plan = change.SchemeName;
                    details.Append("Power plan: ").Append(plan).Append('\n');
                }

                switch (change.Status)
                {
                    case ChangeStatus.Applied:
                        details.Append(DescribeChange(change.Setting, change.From!.Value, change.To!.Value, change.Label)).Append('\n');
                        break;
                    case ChangeStatus.Restored:
                        details.Append(change.Label).Append(": restored to ")
                            .Append(ValueFormatter.Format(change.Setting, change.To!.Value)).Append('\n');
                        break;
                    case ChangeStatus.AlreadySet:
                        details.Append(change.Label).Append(": already ")
                            .Append(ValueFormatter.Format(change.Setting, change.To!.Value)).Append('\n');
                        break;
                    case ChangeStatus.NotAvailable:
                        details.Append(change.Label).Append(": not on this PC, skipped").Append('\n');
                        break;
                    case ChangeStatus.NotApplicable:
                        details.Append(change.Label).Append(": this PC has no lid, skipped").Append('\n');
                        break;
                    case ChangeStatus.Failed:
                        details.Append(change.Label).Append(": not changed. ")
                            .Append(change.Error?.Explanation).Append('\n');
                        break;
                }
            }
        }

        private static void AppendRestoreLines(OperationResult result, StringBuilder details)
        {
            if (result.ReactivatedPlan != null)
            {
                details.Append("Power plan switched back to ").Append(result.ReactivatedPlan).Append('\n');
            }

            string? plan = null;
            foreach (ChangeRecord change in result.Changes)
            {
                if (plan != change.SchemeName && change.Status != ChangeStatus.PlanDeleted)
                {
                    plan = change.SchemeName;
                    details.Append("Power plan: ").Append(plan).Append('\n');
                }

                string original = ValueFormatter.Format(change.Setting, change.To ?? 0);
                switch (change.Status)
                {
                    case ChangeStatus.Restored:
                        details.Append(change.From.HasValue && change.From != change.To
                            ? DescribeChange(change.Setting, change.From.Value, change.To!.Value, change.Label)
                            : change.Label + ": " + original).Append('\n');
                        break;
                    case ChangeStatus.NotAvailable:
                        details.Append(change.Label).Append(": no longer exists, nothing to restore").Append('\n');
                        break;
                    case ChangeStatus.PlanDeleted:
                        details.Append(change.Label).Append(": its power plan was deleted, nothing to restore").Append('\n');
                        break;
                    case ChangeStatus.Failed:
                        details.Append(change.Label).Append(": not restored to ").Append(original).Append(". ")
                            .Append(change.Error?.Explanation).Append('\n');
                        break;
                }
            }
        }

        private static void AppendProblems(OperationResult result, StringBuilder details)
        {
            foreach (string problem in result.Problems)
            {
                details.Append(problem).Append('\n');
            }
        }

        private static string Settings(int count, string singularVerb = "", string pluralVerb = "")
        {
            string noun = count == 1 ? "1 setting" : count.ToString(CultureInfo.InvariantCulture) + " settings";
            string verb = count == 1 ? singularVerb : pluralVerb;
            return verb.Length == 0 ? noun : noun + " " + verb;
        }

        private static string Capitalize(string text) =>
            text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text.Substring(1);
    }
}
