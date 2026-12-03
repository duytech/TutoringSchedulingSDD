using BrightPath.Common;
using BrightPath.Domain;

namespace BrightPath.Application.Sessions;

/// <summary>
/// One day's sessions in order, cancelled ones included. The reader has already picked the day. The rooms and
/// tutors are reference data with endpoints of their own. Pure: no I/O, no database.
/// </summary>
public static class DaySessions
{
    public static List<SessionView> Build(
        IEnumerable<GetDaySessionsResponse> sessions,
        IEnumerable<BookingChange> changes,
        BookingPolicy policy,
        IReadOnlyDictionary<Guid, MovedToView>? moveTargets = null)
    {
        var changesBySession = changes.ToLookup(c => c.SessionId);

        return sessions
            .OrderBy(s => s.StartsAt).ThenBy(s => s.RoomId, StringComparer.Ordinal).ThenBy(s => s.Id)
            .Select(s => ToView(s, changesBySession[s.Id], policy, moveTargets))
            .ToList();
    }

    /// <summary><paramref name="moveTargets"/> holds the sessions moved-to sessions point at, with UTC start times.</summary>
    private static SessionView ToView(
        GetDaySessionsResponse s,
        IEnumerable<BookingChange> changes,
        BookingPolicy policy,
        IReadOnlyDictionary<Guid, MovedToView>? moveTargets)
    {
        var changeViews = BookingChangeViews.From(changes, policy);
        var movedTo = s.MovedToSessionId is { } to && moveTargets?.GetValueOrDefault(to) is { } target
            ? target with { StartsAt = DateTimeUtils.ToLocal(policy.Zone, target.StartsAt) }
            : null;
        var attendeeViews = s.Attendees
            .OrderBy(a => a.LessonId is null).ThenBy(a => a.LessonId, StringComparer.Ordinal).ThenBy(a => a.StudentName, StringComparer.Ordinal)
            .Select(a =>
            {
                var cancelledAt = DateTimeUtils.ToLocal(policy.Zone, a.CancelledAt);
                return new SessionAttendeeView(
                    a.Id, a.StudentId, a.StudentName, a.LessonId, a.Status, cancelledAt, a.CancelledBy, a.Chargeable,
                    a.HasLegacyViolation, a.Note);
            })
            .ToList();

        var startsAt = DateTimeUtils.ToLocal(policy.Zone, s.StartsAt);
        var endsAt = DateTimeUtils.ToLocal(policy.Zone, s.EndsAt);
        var cancelledAt = DateTimeUtils.ToLocal(policy.Zone, s.CancelledAt);
        return new SessionView(
            s.Id,
            s.TutorId,
            s.TutorName,
            s.RoomId,
            startsAt,
            endsAt,
            cancelledAt,
            s.MovedToSessionId,
            movedTo,
            s.HasLegacyViolation,
            attendeeViews,
            changeViews);
    }
}
