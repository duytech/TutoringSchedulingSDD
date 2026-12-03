using BrightPath.Application.Abstractions;

namespace BrightPath.Application.Tutors;

public sealed record TutorView(string Id, string Name, string Subject);

/// <summary>Every tutor, ordered by id. Reference data: the same on every day.</summary>
public sealed class GetTutorsHandler(ITutorRepository tutorRepository)
{
    public async Task<IReadOnlyList<TutorView>> HandleAsync(CancellationToken ct)
    {
        var tutors = await tutorRepository.ListAsync(ct);
        return tutors
            .OrderBy(tutor => tutor.Id, StringComparer.Ordinal)
            .Select(tutor => new TutorView(tutor.Id, tutor.Name, tutor.Subject))
            .ToList();
    }
}
