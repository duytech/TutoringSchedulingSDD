using BrightPath.Common;

namespace BrightPath.Domain;

/// <summary>What the rules need to know about a session. Built from the database, the seed plan or a new booking.</summary>
public sealed record RuleSession(
    Guid Id,
    string TutorId,
    string TutorName,
    string RoomId,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    bool IsCancelled,
    IReadOnlyList<RuleAttendee> Attendees);

public sealed record RuleAttendee(Guid StudentId, string StudentName, string Status, string? LessonId);

public sealed record ScheduleViolation(
    string Rule,
    DateOnly Date,
    IReadOnlyList<Guid> SessionIds,
    IReadOnlyList<string> LessonIds,
    string Message);

/// <summary>Stable codes. The create endpoint uses them as conflict kinds in its 409.</summary>
public static class RuleCodes
{
    public const string RoomOverlap = "room-overlap";
    public const string TutorOverlap = "tutor-overlap";
    public const string StudentOverlap = "student-overlap";
    public const string TutorLoad = "tutor-load";
    public const string ClosedDay = "closed-day";
    public const string OutsideHours = "outside-hours";
    public const string TooManyAttendees = "too-many-attendees";

    /// <summary>Also the order a report lists them in, within one date.</summary>
    public static readonly string[] All =
        [RoomOverlap, TutorOverlap, StudentOverlap, TutorLoad, ClosedDay, OutsideHours, TooManyAttendees];

    /// <summary>
    /// Create only, so not in <see cref="All"/>: history is always in the past, and the report must not flag it.
    /// </summary>
    public const string InThePast = "in-the-past";

    /// <summary>Cancel only: a session that has started is a lesson or a no-show, not a cancellation.</summary>
    public const string AlreadyStarted = "already-started";

    /// <summary>Cancel only.</summary>
    public const string AlreadyCancelled = "already-cancelled";
}

/// <summary>
/// Every centre rule, written once. The violation report runs it over the whole schedule, and the create
/// endpoint runs it over a new session plus that day's sessions, so the two can never disagree.
/// Cancelled sessions and cancelled attendees hold nothing. A no-show still holds its slot.
/// </summary>
public static class ScheduleRules
{
    public static List<ScheduleViolation> Check(IEnumerable<RuleSession> sessions, BookingPolicy policy)
    {
        var active = sessions
            .Where(session => !session.IsCancelled)
            .Select(session => session with { Attendees = session.Attendees.Where(attendee => attendee.Status != AttendeeStatus.Cancelled).ToList() })
            .OrderBy(session => session.StartsAt).ThenBy(session => GetLowestLessonId(session.Attendees), StringComparer.Ordinal)
            .ToList();

        List<ScheduleViolation> violations =
        [
            .. CheckRoomOverlaps(active, policy.Zone),
            .. CheckTutorOverlaps(active, policy.Zone),
            .. CheckStudentOverlaps(active, policy.Zone),
            .. CheckTutorLoad(active, policy),
            .. CheckClosedDays(active, policy),
            .. CheckOpeningHours(active, policy),
            .. CheckAttendeeLimit(active, policy),
        ];

        return violations
            .OrderBy(violation => violation.Date).ThenBy(violation => Array.IndexOf(RuleCodes.All, violation.Rule)).ThenBy(violation => violation.LessonIds.FirstOrDefault() ?? "", StringComparer.Ordinal).ThenBy(violation => violation.SessionIds[0])
            .ToList();
    }

    private static IEnumerable<ScheduleViolation> CheckRoomOverlaps(List<RuleSession> sessions, TimeZoneInfo zone)
    {
        var overlappingPairs = FindOverlappingPairs(sessions, session => session.RoomId);
        var violations = overlappingPairs.Select(pair =>
        {
            var firstStartTime = pair.A.StartsAt.ToTimeString(zone);
            var secondStartTime = pair.B.StartsAt.ToTimeString(zone);
            var message = $"{pair.A.RoomId} holds two sessions at once: {pair.A.TutorId} at {firstStartTime} and {pair.B.TutorId} at {secondStartTime}.";
            return CreateViolation(RuleCodes.RoomOverlap, [pair.A, pair.B], message, zone);
        });
        return violations;
    }

    private static IEnumerable<ScheduleViolation> CheckTutorOverlaps(List<RuleSession> sessions, TimeZoneInfo zone)
    {
        var overlappingPairs = FindOverlappingPairs(sessions, session => session.TutorId);
        var violations = overlappingPairs.Select(pair =>
        {
            var message = BuildTutorOverlapMessage(pair.A, pair.B, zone);
            return CreateViolation(RuleCodes.TutorOverlap, [pair.A, pair.B], message, zone);
        });
        return violations;
    }

    private static string BuildTutorOverlapMessage(RuleSession first, RuleSession second, TimeZoneInfo zone)
    {
        var tutor = $"{first.TutorId} {first.TutorName}";
        var firstStartTime = first.StartsAt.ToTimeString(zone);
        var secondStartTime = second.StartsAt.ToTimeString(zone);
        var isSameRoom = first.RoomId == second.RoomId;
        var isSameStart = first.StartsAt == second.StartsAt;

        return (isSameRoom, isSameStart) switch
        {
            (true, true) => $"{tutor} has two sessions in {first.RoomId} at {firstStartTime}.",
            (true, false) => $"{tutor} has two sessions in {first.RoomId}, at {firstStartTime} and {secondStartTime}.",
            (false, true) => $"{tutor} is in {first.RoomId} and {second.RoomId} at {firstStartTime}.",
            (false, false) => $"{tutor} is in {first.RoomId} at {firstStartTime} and in {second.RoomId} at {secondStartTime}.",
        };
    }

    private static IEnumerable<ScheduleViolation> CheckStudentOverlaps(List<RuleSession> sessions, TimeZoneInfo zone)
    {
        var attendances = sessions.SelectMany(session =>
            session.Attendees.Select(attendee => (Attendee: attendee, Session: session)));
        var attendancesByStudent = attendances.GroupBy(attendance => attendance.Attendee.StudentId);
        var pairs = attendancesByStudent.SelectMany(group => ListPairs(group.ToList()));
        var overlappingPairs = pairs.Where(pair =>
            pair.A.Session.Id != pair.B.Session.Id && IsOverlapping(pair.A.Session, pair.B.Session));
        var violations = overlappingPairs.Select(pair =>
        {
            var firstSession = pair.A.Session;
            var secondSession = pair.B.Session;
            var message = BuildStudentOverlapMessage(pair.A.Attendee.StudentName, firstSession, secondSession, zone);
            return CreateViolation(
                RuleCodes.StudentOverlap,
                [firstSession, secondSession],
                message,
                zone,
                lessonIds: [pair.A.Attendee.LessonId, pair.B.Attendee.LessonId]);
        });
        return violations;
    }

    private static string BuildStudentOverlapMessage(
        string studentName, RuleSession first, RuleSession second, TimeZoneInfo zone)
    {
        var firstRoomAndTutor = $"{first.RoomId} with {first.TutorId}";
        var secondRoomAndTutor = $"{second.RoomId} with {second.TutorId}";
        var firstStartTime = first.StartsAt.ToTimeString(zone);
        var secondStartTime = second.StartsAt.ToTimeString(zone);
        var where = first.StartsAt == second.StartsAt
            ? $"in {firstRoomAndTutor} and in {secondRoomAndTutor} at {firstStartTime}"
            : $"in {firstRoomAndTutor} at {firstStartTime} and in {secondRoomAndTutor} at {secondStartTime}";
        return $"{studentName} is {where}.";
    }

    private static IEnumerable<ScheduleViolation> CheckTutorLoad(List<RuleSession> sessions, BookingPolicy policy)
    {
        var max = policy.Options.MaxSessionsPerTutorPerDay;
        return sessions
            .GroupBy(session => (session.TutorId, Date: session.StartsAt.GetDateOnly(policy.Zone)))
            .Where(tutorDay => tutorDay.Count() > max)
            .Select(tutorDay => CreateViolation(
                RuleCodes.TutorLoad,
                tutorDay.ToList(),
                $"{tutorDay.First().TutorId} {tutorDay.First().TutorName} has {tutorDay.Count()} sessions on {tutorDay.Key.Date.ToDateString()}; the limit is {max}.",
                policy.Zone));
    }

    private static IEnumerable<ScheduleViolation> CheckClosedDays(List<RuleSession> sessions, BookingPolicy policy) =>
        sessions
            .Where(session =>
            {
                var date = session.StartsAt.GetDateOnly(policy.Zone);
                return policy.Options.ClosedDays.Contains(date.DayOfWeek);
            })
            .Select(session =>
            {
                var date = session.StartsAt.GetDateOnly(policy.Zone);
                return CreateViolation(
                    RuleCodes.ClosedDay,
                    [session],
                    $"{GetStudentNames(session.Attendees)} in {session.RoomId} with {session.TutorId} at {session.StartsAt.ToTimeString(policy.Zone)} on {date.DayOfWeek} {date.ToDateString()}; the centre is closed on {date.DayOfWeek}s.",
                    policy.Zone);
            });

    private static IEnumerable<ScheduleViolation> CheckOpeningHours(List<RuleSession> sessions, BookingPolicy policy)
    {
        var (opens, closes) = (policy.Options.OpensAt, policy.Options.ClosesAt);
        return sessions
            .Where(session =>
                session.StartsAt.GetTimeOnly(policy.Zone) < opens
                || session.EndsAt.GetTimeOnly(policy.Zone) > closes
                || session.EndsAt.GetDateOnly(policy.Zone) != session.StartsAt.GetDateOnly(policy.Zone))
            .Select(session =>
            {
                var message =
                    $"{GetStudentNames(session.Attendees)} in {session.RoomId} with {session.TutorId} runs {session.StartsAt.ToTimeString(policy.Zone)}–{session.EndsAt.ToTimeString(policy.Zone)}, " +
                    $"outside opening hours {opens.ToTimeString()}–{closes.ToTimeString()}.";
                return CreateViolation(RuleCodes.OutsideHours, [session], message, policy.Zone);
            });
    }

    private static IEnumerable<ScheduleViolation> CheckAttendeeLimit(List<RuleSession> sessions, BookingPolicy policy)
    {
        var max = policy.Options.MaxAttendeesPerSession;
        return sessions
            .Where(session => session.Attendees.Count > max)
            .Select(session => CreateViolation(
                RuleCodes.TooManyAttendees,
                [session],
                $"The session in {session.RoomId} with {session.TutorId} at {session.StartsAt.ToTimeString(policy.Zone)} has {session.Attendees.Count} attendees; the limit is {max}.",
                policy.Zone));
    }

    /// <summary>Lesson IDs default to every attendee of the given sessions, in session order.</summary>
    private static ScheduleViolation CreateViolation(
        string rule,
        List<RuleSession> sessions,
        string message,
        TimeZoneInfo zone,
        IEnumerable<string?>? lessonIds = null)
    {
        var date = sessions[0].StartsAt.GetDateOnly(zone);
        var sessionIds = sessions.Select(session => session.Id).ToList();
        var attendeeLessonIds = sessions.SelectMany(session => session.Attendees.Select(attendee => attendee.LessonId).Order(StringComparer.Ordinal));
        var violationLessonIds = (lessonIds ?? attendeeLessonIds).OfType<string>().ToList();
        return new(rule, date, sessionIds, violationLessonIds, message);
    }

    // Half-open [start, end), the same as the tstzrange in the exclusion constraints.
    private static bool IsOverlapping(RuleSession first, RuleSession second) => first.StartsAt < second.EndsAt && second.StartsAt < first.EndsAt;

    private static IEnumerable<(RuleSession A, RuleSession B)> FindOverlappingPairs(
        List<RuleSession> sessions, Func<RuleSession, string> key)
    {
        var sessionGroups = sessions.GroupBy(key);
        var pairs = sessionGroups.SelectMany(group => ListPairs(group.ToList()));
        var overlappingPairs = pairs.Where(pair => IsOverlapping(pair.A, pair.B));
        return overlappingPairs;
    }

    /// <summary>Every unordered pair, keeping the input order inside each pair.</summary>
    private static IEnumerable<(T A, T B)> ListPairs<T>(List<T> items)
    {
        for (var firstIndex = 0; firstIndex < items.Count; firstIndex++)
            for (var secondIndex = firstIndex + 1; secondIndex < items.Count; secondIndex++)
                yield return (items[firstIndex], items[secondIndex]);
    }

    /// <summary>The lowest lesson ID of the attendees (ordinal), or "" when none has one. A stable tie-breaker.</summary>
    private static string GetLowestLessonId(IEnumerable<RuleAttendee> attendees) =>
        attendees.Select(attendee => attendee.LessonId).Where(lessonId => lessonId is not null).Order(StringComparer.Ordinal).FirstOrDefault() ?? "";

    /// <summary>For example "Le Minh Chau and Vu Ha My".</summary>
    private static string GetStudentNames(IEnumerable<RuleAttendee> attendees) => string.Join(" and ", attendees.Select(attendee => attendee.StudentName));
}
