using BrightPath.Application.Abstractions;
using BrightPath.Application.Common;
using BrightPath.Common;
using BrightPath.Domain;

namespace BrightPath.Application.Sessions;

/// <summary><c>roomId</c> and <c>durationMin</c> default to the old session's. The tutor never changes.</summary>
public sealed record MoveSessionRequest(
    string? StartsAt, string? RoomId, int? DurationMin, string? MovedBy, string? Note);

/// <summary>
/// Move a session to a new time, room or length. In one transaction the old session is cancelled, the new one is
/// created, and the old one points at the new one.
/// </summary>
public sealed class MoveSessionHandler(
    ITutorRepository tutorRepository,
    IRoomRepository roomRepository,
    ISessionRepository sessionRepository,
    IBookingChangeRepository bookingChangeRepository,
    IBookingLocks bookingLocks,
    IUnitOfWork unitOfWork,
    SessionViewLoader sessionViewLoader,
    BookingPolicy bookingPolicy,
    TimeProvider timeProvider)
{
    public async Task<Result<SessionView>> HandleAsync(Guid sessionId, MoveSessionRequest request, CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();
        if (!SessionInput.TryParseWithOffset(request.StartsAt, out var startsAt))
        {
            errors["startsAt"] = [SessionInput.StartsAtError];
        }

        var isRoomKnown = request.RoomId is { } roomId
            ? await roomRepository.ExistsAsync(roomId, ct)
            : true;
        if (!isRoomKnown)
        {
            errors["roomId"] = [$"No room '{request.RoomId}'."];
        }

        var isDurationInvalid = request.DurationMin is { } duration && !SessionInput.Durations.Contains(duration);
        if (isDurationInvalid)
        {
            errors["durationMin"] = [SessionInput.DurationError];
        }

        var isMovedByValid = request.MovedBy is { } movedBy && CancelledBy.All.Contains(movedBy);
        if (!isMovedByValid)
        {
            errors["movedBy"] = [$"Must be one of: {string.Join(", ", CancelledBy.All)}."];
        }

        if (request.Note is { Length: > SessionInput.MaxNoteLength })
        {
            errors["note"] = [SessionInput.NoteError];
        }

        if (errors.Count > 0)
        {
            return new ValidationError(errors);
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);

        // A move and a cancel of the same session take turns, so a session cannot be moved after it was cancelled.
        var old = await sessionRepository.GetForUpdateAsync(sessionId, ct);
        if (old is null)
        {
            return new NotFoundError("Session not found", $"No session {sessionId}.");
        }

        var source = new MoveSource(
            old.Id, old.RoomId, old.StartsAt, old.EndsAt, old.CancelledAt,
            old.Attendees.Select(a => a.SourceLessonId).OfType<string>().Order(StringComparer.Ordinal).ToList());

        var startsUtc = startsAt.ToUniversalTime();
        var newRoomId = request.RoomId ?? old.RoomId;
        var newDuration = request.DurationMin ?? (int)(old.EndsAt - old.StartsAt).TotalMinutes;
        if (MoveCheck.IsNoop(source, startsUtc, newRoomId, newDuration))
        {
            var noopErrors = new Dictionary<string, string[]>
            {
                ["startsAt"] = ["Nothing to move: same time, room and length."],
            };
            return new ValidationError(noopErrors);
        }

        var now = timeProvider.GetUtcNow();
        var date = DateTimeUtils.GetLocalDate(bookingPolicy.Zone, startsUtc);
        var tutor = await tutorRepository.FindAsync(old.TutorId, ct);
        var booked = old.Attendees.Where(a => a.Status == AttendeeStatus.Booked).ToList();
        var newId = Guid.CreateVersion7();
        var candidate = new RuleSession(
            newId, old.TutorId, tutor!.Name, newRoomId, startsUtc, startsUtc.AddMinutes(newDuration), IsCancelled: false,
            booked.Select(a => new RuleAttendee(a.StudentId, a.Student.Name, AttendeeStatus.Booked, null)).ToList());

        // Same lock as create: the new day's tutor load is counted with no other booking for that tutor in between.
        await bookingLocks.LockTutorDayAsync(old.TutorId, date, ct);

        var sameDay = await sessionRepository.ListActiveOnAsync(date, ct);

        var conflicts = MoveCheck.FindConflicts(source, candidate, sameDay, now, bookingPolicy);
        if (conflicts.Count > 0)
        {
            return new ConflictError(conflicts);
        }

        // Give the old slot up first, so a move that overlaps it (14:00 -> 14:30 in the same room) does not
        // collide with its own old row in the constraints. A move is never chargeable (Q8).
        old.CancelledAt = now;
        foreach (var attendee in booked)
        {
            attendee.Status = AttendeeStatus.Cancelled;
            attendee.CancelledAt = now;
            attendee.CancelledBy = request.MovedBy;
            attendee.Chargeable = false;
        }

        await unitOfWork.SaveChangesAsync(ct);

        var (noteOnOld, noteOnNew) = MoveCheck.BuildNotes(source, startsUtc, newRoomId, request.Note, bookingPolicy);
        var newSession = new Session
        {
            Id = newId,
            TutorId = old.TutorId,
            RoomId = newRoomId,
            StartsAt = candidate.StartsAt,
            EndsAt = candidate.EndsAt,
            Attendees = booked
                .Select(a => new Attendee
                {
                    Id = Guid.CreateVersion7(),
                    SessionId = newId,
                    StudentId = a.StudentId,
                    Status = AttendeeStatus.Booked,
                })
                .ToList(),
        };
        sessionRepository.Add(newSession);
        old.MovedToSessionId = newId;
        var movedOnOldChange = new BookingChange
        {
            Id = Guid.CreateVersion7(),
            SessionId = old.Id,
            Kind = ChangeKind.Moved,
            ChangedAt = now,
            ChangedBy = request.MovedBy,
            AfterCutoff = bookingPolicy.IsAfterCutoff(now, old.StartsAt),
            Note = noteOnOld,
        };
        var movedOnNewChange = new BookingChange
        {
            Id = Guid.CreateVersion7(),
            SessionId = newId,
            Kind = ChangeKind.Moved,
            ChangedAt = now,
            ChangedBy = request.MovedBy,
            AfterCutoff = bookingPolicy.IsAfterCutoff(now, startsUtc),
            Note = noteOnNew,
        };
        bookingChangeRepository.AddChanges(movedOnOldChange, movedOnNewChange);

        try
        {
            await unitOfWork.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch (SlotTakenException ex)
        {
            // Disposing the transaction rolls back the cancel too.
            var raceConflict = RaceConflict.Create(ex.Slot, candidate, date);
            return new ConflictError([raceConflict]);
        }

        var sessionView = await sessionViewLoader.LoadAsync(newId, ct);
        return sessionView!;
    }
}
