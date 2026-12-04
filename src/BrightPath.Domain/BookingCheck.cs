using BrightPath.Common;

namespace BrightPath.Domain;

/// <summary>
/// The conflicts of a new session: it must not start in the past, and it must break none of the centre rules
/// together with the sessions already on its day. Pure: no I/O, no database.
/// </summary>
public static class BookingCheck
{
    /// <summary>
    /// Only violations the new session is part of. A rule the day already broke (T1's 7 sessions on 03-06) is not
    /// the new booking's fault, unless the booking adds to it. <c>in-the-past</c> comes first.
    /// </summary>
    public static List<ScheduleViolation> FindConflicts(
        RuleSession ruleSession, IEnumerable<RuleSession> sameDayRuleSessions, DateTimeOffset now, BookingPolicy policy)
    {
        var conflicts = new List<ScheduleViolation>();
        var isInPast = ruleSession.StartsAt < now;
        if (isInPast)
        {
            var message =
                $"The session starts at {ruleSession.StartsAt.ToDateTimeString(policy.Zone)}, " +
                $"before now ({now.ToDateTimeString(policy.Zone)}).";
            var sessionDate = ruleSession.StartsAt.GetDateOnly(policy.Zone);
            var inThePastConflict = new ScheduleViolation(RuleCodes.InThePast, sessionDate, [ruleSession.Id], [], message);
            conflicts.Add(inThePastConflict);
        }

        // The day as it would be with the booking: an older copy of the rule session is replaced, not counted twice.
        List<RuleSession> dayWithRuleSession = [.. sameDayRuleSessions.Where(session => session.Id != ruleSession.Id), ruleSession];

        var ruleSessionViolations = ScheduleRules
            .Check(dayWithRuleSession, policy)
            .Where(violation => violation.SessionIds.Contains(ruleSession.Id));

        conflicts.AddRange(ruleSessionViolations);

        return conflicts;
    }
}
