using BrightPath.Application.Sessions;
using BrightPath.Application.Tutors;
using BrightPath.Common;
using BrightPath.Domain;
using BrightPath.Infrastructure.Seed;

namespace BrightPath.Api.UnitTests.Infrastructure;

/// <summary>The real export through <see cref="SeedPlanner"/>, as each day view reads it. No database.</summary>
internal sealed record SeedExport(
    IReadOnlyList<Tutor> Tutors,
    IReadOnlyList<GetDaySessionsResponse> ForDaySessions,
    IReadOnlyList<GetDaySessionsByTutorResponse> ForTutorDay,
    IReadOnlyList<BookingChange> Changes)
{
    /// <summary>The real export planned by <see cref="SeedPlanner"/>, as the seed loader plans it.</summary>
    public static SeedPlan LoadPlan(BookingPolicy policy)
    {
        var tutorsPath = Path.Combine(SeedCsv.Directory, "tutors.csv");
        var lessonsPath = Path.Combine(SeedCsv.Directory, "lessons_export.csv");
        var tutorRows = SeedCsv.ReadTutors(tutorsPath);
        var lessonRows = SeedCsv.ReadLessons(lessonsPath);
        return SeedPlanner.Plan(tutorRows, lessonRows, policy);
    }

    public static SeedExport Load(BookingPolicy policy)
    {
        var plan = LoadPlan(policy);
        var tutors = plan.Tutors.ToDictionary(t => t.Id, t => t.Name);
        var students = plan.Students.ToDictionary(s => s.Id, s => s.Name);
        var forDaySessions = plan.Sessions.Select(session => ToDayResponse(session, tutors, students)).ToList();
        var forTutorDay = plan.Sessions.Select(session => ToTutorDayResponse(session, tutors, students)).ToList();

        return new SeedExport(plan.Tutors, forDaySessions, forTutorDay, plan.Changes);
    }

    private static GetDaySessionsResponse ToDayResponse(
        Session session, Dictionary<string, string> tutors, Dictionary<Guid, string> students)
    {
        var attendees = session.Attendees
            .Select(a => new GetDaySessionsResponse.Attendee(
                a.Id, a.StudentId, students[a.StudentId], a.SourceLessonId, a.Status, a.CancelledAt, a.CancelledBy,
                a.Chargeable, a.LegacyViolation, a.Note))
            .ToList();
        return new GetDaySessionsResponse(
            session.Id, session.TutorId, tutors[session.TutorId], session.RoomId, session.StartsAt, session.EndsAt,
            session.CancelledAt, session.MovedToSessionId,
            session.LegacyViolation, attendees);
    }

    private static GetDaySessionsByTutorResponse ToTutorDayResponse(
        Session session, Dictionary<string, string> tutors, Dictionary<Guid, string> students)
    {
        var attendees = session.Attendees
            .Select(a => new GetDaySessionsByTutorResponse.Attendee(
                a.Id, a.StudentId, students[a.StudentId], a.SourceLessonId, a.Status, a.CancelledAt, a.CancelledBy,
                a.Chargeable, a.LegacyViolation, a.Note))
            .ToList();
        return new GetDaySessionsByTutorResponse(
            session.Id, session.TutorId, tutors[session.TutorId], session.RoomId, session.StartsAt, session.EndsAt,
            session.CancelledAt, session.MovedToSessionId,
            session.LegacyViolation, attendees);
    }

    /// <summary>The sessions starting on the local date, as the reader's GetDaySessionsAsync loads them.</summary>
    public List<GetDaySessionsResponse> GetDaySessionsOn(DateOnly date, BookingPolicy policy) =>
        ForDaySessions.Where(s => DateTimeUtils.GetLocalDate(policy.Zone, s.StartsAt) == date).ToList();

    /// <summary>One tutor's sessions starting on the local date, as the reader's GetDaySessionsByTutorAsync loads them.</summary>
    public List<GetDaySessionsByTutorResponse> GetTutorDayOn(string tutorId, DateOnly date, BookingPolicy policy) =>
        ForTutorDay
            .Where(s => s.TutorId == tutorId && DateTimeUtils.GetLocalDate(policy.Zone, s.StartsAt) == date)
            .ToList();
}
