using BrightPath.Common;

namespace BrightPath.Domain;

/// <summary>What the move check needs to know about the session being moved.</summary>
public sealed record MoveSource(
    Guid Id, string RoomId, DateTimeOffset StartsAt, DateTimeOffset EndsAt, DateTimeOffset? CancelledAt,
    IReadOnlyList<string> LessonIds);

/// <summary>
/// Moving a session: the old one must still be ahead and active, and the new slot must pass every rule a new
/// booking passes, with the old session left out of its day, since it is being given up. Pure: no I/O, no database.
/// </summary>
public static class MoveCheck
{
    /// <summary>
    /// The old session's conflicts (<c>already-started</c>, <c>already-cancelled</c>), then the new slot's, in the
    /// create order. <paramref name="sameDay"/> is the new date's active sessions; the old one is removed here.
    /// </summary>
    public static List<ScheduleViolation> FindConflicts(
        MoveSource old, RuleSession candidate, IEnumerable<RuleSession> sameDay, DateTimeOffset now, BookingPolicy policy)
    {
        var conflicts = new List<ScheduleViolation>();
        var hasStarted = now >= old.StartsAt;
        if (hasStarted)
        {
            var message =
                $"The session started at {DateTimeUtils.FormatLocalDateTime(policy.Zone, old.StartsAt)}, " +
                $"before now ({DateTimeUtils.FormatLocalDateTime(policy.Zone, now)}).";
            var alreadyStartedConflict = CreateOldConflict(old, RuleCodes.AlreadyStarted, message, policy);
            conflicts.Add(alreadyStartedConflict);
        }

        if (old.CancelledAt is { } cancelledAt)
        {
            var message = $"The session was already cancelled at {DateTimeUtils.FormatLocalDateTime(policy.Zone, cancelledAt)}.";
            var alreadyCancelledConflict = CreateOldConflict(old, RuleCodes.AlreadyCancelled, message, policy);
            conflicts.Add(alreadyCancelledConflict);
        }

        var sameDayWithoutOld = sameDay.Where(session => session.Id != old.Id);
        var candidateConflicts = BookingCheck.FindConflicts(candidate, sameDayWithoutOld, now, policy);
        conflicts.AddRange(candidateConflicts);
        return conflicts;
    }

    /// <summary>True when the move would change nothing: the same start, room and length.</summary>
    public static bool IsNoop(MoveSource old, DateTimeOffset startsAt, string roomId, int durationMin) =>
        startsAt == old.StartsAt
        && roomId == old.RoomId
        && durationMin == (int)(old.EndsAt - old.StartsAt).TotalMinutes;

    /// <summary>The notes on the two <c>moved</c> changes: "to …" on the old session, "from …" on the new one.</summary>
    public static (string OnOld, string OnNew) BuildNotes(
        MoveSource old, DateTimeOffset newStartsAt, string newRoomId, string? note, BookingPolicy policy)
    {
        var suffix = string.IsNullOrWhiteSpace(note) ? "" : $"; {note}";
        return (
            $"to {DateTimeUtils.FormatLocalDateTime(policy.Zone, newStartsAt)} in {newRoomId}{suffix}",
            $"from {DateTimeUtils.FormatLocalDateTime(policy.Zone, old.StartsAt)} in {old.RoomId}{suffix}");
    }

    private static ScheduleViolation CreateOldConflict(MoveSource old, string rule, string message, BookingPolicy policy)
    {
        var oldDate = DateTimeUtils.GetLocalDate(policy.Zone, old.StartsAt);
        return new(rule, oldDate, [old.Id], old.LessonIds, message);
    }
}
