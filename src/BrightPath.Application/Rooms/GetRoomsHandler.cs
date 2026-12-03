using BrightPath.Application.Abstractions;

namespace BrightPath.Application.Rooms;

public sealed record RoomView(string Id);

/// <summary>Every room, ordered by id. Reference data: the same on every day.</summary>
public sealed class GetRoomsHandler(IRoomRepository roomRepository)
{
    public async Task<IReadOnlyList<RoomView>> HandleAsync(CancellationToken ct)
    {
        var roomIds = await roomRepository.ListIdsAsync(ct);
        return roomIds
            .Order(StringComparer.Ordinal)
            .Select(roomId => new RoomView(roomId))
            .ToList();
    }
}
