using BrightPath.Application.Abstractions;
using BrightPath.Common;
using BrightPath.Domain;

namespace BrightPath.Application.Sessions;

/// <summary>Loads one session in the same shape as an item of the day's sessions. The write use cases answer with it too.</summary>
public sealed class SessionViewLoader(ISessionReader sessionReader, IBookingChangeRepository bookingChangeRepository, BookingPolicy bookingPolicy)
{
    /// <summary>Null when there is no such session.</summary>
    public async Task<SessionView?> LoadAsync(Guid sessionId, CancellationToken ct)
    {
        var session = await sessionReader.GetSessionAsync(sessionId, ct);
        if (session is null)
        {
            return null;
        }

        var changes = await bookingChangeRepository.ListChangesAsync([session.Id], ct);
        Guid[] moveTargetIds = session.MovedToSessionId is { } targetId ? [targetId] : [];
        var moveTargets = await sessionReader.GetMoveTargetsAsync(moveTargetIds, ct);
        return ToView(session, changes, bookingPolicy.Zone, moveTargets);
    }

    /// <summary><paramref name="moveTargets"/> holds the sessions moved-to sessions point at, with UTC start times.</summary>
    private static SessionView ToView(
        GetSessionResponse session,
        IEnumerable<BookingChange> changes,
        TimeZoneInfo zone,
        IReadOnlyDictionary<Guid, MovedToView>? moveTargets)
    {
        var changeViews = BookingChangeViews.From(changes, zone);
        var movedTo = session.MovedToSessionId is { } to && moveTargets?.GetValueOrDefault(to) is { } target
            ? target with { StartsAt = target.StartsAt.ToTimeZone(zone) }
            : null;
        var attendeeViews = session.Attendees
            .OrderBy(a => a.LessonId is null).ThenBy(a => a.LessonId, StringComparer.Ordinal).ThenBy(a => a.StudentName, StringComparer.Ordinal)
            .Select(a =>
            {
                var cancelledAt = a.CancelledAt.ToTimeZone(zone);
                return new SessionAttendeeView(
                    a.Id, a.StudentId, a.StudentName, a.LessonId, a.Status, cancelledAt, a.CancelledBy, a.Chargeable,
                    a.HasLegacyViolation, a.Note);
            })
            .ToList();

        var startsAt = session.StartsAt.ToTimeZone(zone);
        var endsAt = session.EndsAt.ToTimeZone(zone);
        var cancelledAt = session.CancelledAt.ToTimeZone(zone);
        return new SessionView(
            session.Id,
            session.TutorId,
            session.TutorName,
            session.RoomId,
            startsAt,
            endsAt,
            cancelledAt,
            session.MovedToSessionId,
            movedTo,
            session.HasLegacyViolation,
            attendeeViews,
            changeViews);
    }
}
