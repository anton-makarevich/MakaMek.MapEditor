using Avalonia;
using Sanet.MakaMek.Avalonia.Controls.Services;

namespace Sanet.MakaMek.MapEditor.Services;

public sealed class AvaloniaResourcesLocator : IAvaloniaResourcesLocator
{
    public object? TryFindResource(string key)
    {
        return Application.Current?.Resources.TryGetResource(key, null, out var resource) == true
            ? resource
            : null;
    }
}
