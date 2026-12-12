namespace Cirrus.Application.Models;

public sealed record AudioOutputDeviceOption(
    string Id,
    string Name,
    bool IsDefault
);
