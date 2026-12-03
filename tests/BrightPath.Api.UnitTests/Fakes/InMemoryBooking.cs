using BrightPath.Application.Abstractions;
using BrightPath.Application.Sessions;
using BrightPath.Application.Tutors;
using BrightPath.Domain;

namespace BrightPath.Api.UnitTests.Fakes;

/// <summary>
/// The Application ports in memory, so a use case runs with no database. The day holds no other session, so every
/// slot is free unless a test makes the next save fail.
/// </summary>
internal sealed class InMemoryBooking : ITutorRepository, IRoomRepository, IStudentRepository, ISessionRepository, IBookingChangeRepository, ISessionReader, IBookingLocks, IUnitOfWork
{
    public List<Tutor> Tutors { get; } = [new() { Id = "T2", Name = "Minh Quan", Subject = "English" }];
    public List<string> RoomIds { get; } = ["R1", "R2", "R3", "R4", "R5", "R6"];
    public List<Student> Students { get; } = [new() { Id = Guid.CreateVersion7(), Name = "Vu Ha My" }];
    public List<Session> Sessions { get; } = [];
    public List<BookingChange> Changes { get; } = [];
    public int Commits { get; private set; }

    /// <summary>When set, the next save throws it, as a race refused by the database would.</summary>
    public SlotTakenException? FailNextSave { get; set; }

    // ITutorRepository

    public Task<Tutor?> FindAsync(string tutorId, CancellationToken ct) =>
        Task.FromResult(Tutors.SingleOrDefault(t => t.Id == tutorId));

    public Task<List<Tutor>> ListAsync(CancellationToken ct) => Task.FromResult(Tutors.ToList());

    // IRoomRepository

    public Task<bool> ExistsAsync(string roomId, CancellationToken ct) => Task.FromResult(RoomIds.Contains(roomId));

    public Task<List<string>> ListIdsAsync(CancellationToken ct) => Task.FromResult(RoomIds.ToList());

    // IStudentRepository

    public Task<List<Student>> FindManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) =>
        Task.FromResult(Students.Where(s => ids.Contains(s.Id)).ToList());

    // Explicit: ITutorRepository.ListAsync has the same signature apart from the return type.
    Task<List<Student>> IStudentRepository.ListAsync(CancellationToken ct) => Task.FromResult(Students.ToList());

    // ISessionRepository

    public Task<Session?> GetForUpdateAsync(Guid sessionId, CancellationToken ct) =>
        Task.FromResult(Sessions.SingleOrDefault(s => s.Id == sessionId));

    public Task<List<RuleSession>> ListActiveOnAsync(DateOnly date, CancellationToken ct) =>
        Task.FromResult(new List<RuleSession>());

    public Task<List<RuleSession>> ListActiveBetweenAsync(DateOnly? from, DateOnly? to, CancellationToken ct) =>
        Task.FromResult(new List<RuleSession>());

    public void Add(Session session) => Sessions.Add(session);

    // IBookingChangeRepository

    public Task<List<BookingChange>> ListChangesAsync(IReadOnlyCollection<Guid> sessionIds, CancellationToken ct) =>
        Task.FromResult(Changes.Where(c => sessionIds.Contains(c.SessionId)).ToList());

    public void AddChanges(params BookingChange[] changes) => Changes.AddRange(changes);

    // ISessionReader

    public Task<List<GetDaySessionsResponse>> GetDaySessionsAsync(DateOnly date, CancellationToken ct) =>
        Task.FromResult(new List<GetDaySessionsResponse>());

    public Task<List<GetDaySessionsByTutorResponse>> GetDaySessionsByTutorAsync(DateOnly date, string tutorId, CancellationToken ct) =>
        Task.FromResult(new List<GetDaySessionsByTutorResponse>());

    public Task<GetSessionResponse?> GetSessionAsync(Guid sessionId, CancellationToken ct) =>
        Task.FromResult(Sessions.Where(s => s.Id == sessionId).Select(ToGetSessionResponse).SingleOrDefault());

    public Task<Dictionary<Guid, MovedToView>> GetMoveTargetsAsync(IReadOnlyCollection<Guid> targetIds, CancellationToken ct) =>
        Task.FromResult(new Dictionary<Guid, MovedToView>());

    // IBookingLocks

    public Task LockTutorDayAsync(string tutorId, DateOnly date, CancellationToken ct) => Task.CompletedTask;

    // IUnitOfWork

    public Task<ITransaction> BeginTransactionAsync(CancellationToken ct) =>
        Task.FromResult<ITransaction>(new Transaction(this));

    public Task SaveChangesAsync(CancellationToken ct)
    {
        if (FailNextSave is { } failure)
        {
            FailNextSave = null;
            throw failure;
        }

        return Task.CompletedTask;
    }

    private GetSessionResponse ToGetSessionResponse(Session session)
    {
        var attendees = session.Attendees
            .Select(a => new GetSessionResponse.Attendee(
                a.Id, a.StudentId, Students.Single(st => st.Id == a.StudentId).Name, a.SourceLessonId, a.Status,
                a.CancelledAt, a.CancelledBy, a.Chargeable, a.LegacyViolation, a.Note))
            .ToList();
        return new GetSessionResponse(
            session.Id,
            session.TutorId,
            Tutors.Single(t => t.Id == session.TutorId).Name,
            session.RoomId,
            session.StartsAt,
            session.EndsAt,
            session.CancelledAt,
            session.MovedToSessionId,
            session.LegacyViolation,
            attendees);
    }

    private sealed class Transaction(InMemoryBooking store) : ITransaction
    {
        public Task CommitAsync(CancellationToken ct)
        {
            store.Commits++;
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
