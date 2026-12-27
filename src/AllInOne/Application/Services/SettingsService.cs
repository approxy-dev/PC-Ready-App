using AllInOne.Domain.Settings;
using AllInOne.Infrastructure.Storage;

namespace AllInOne.Application.Services;

public sealed class SettingsService : ISettingsService
{
    private readonly SettingsStorage _storage;

    public AppSettings Current { get; private set; } = new();

    public SettingsService(SettingsStorage storage)
    {
        _storage = storage;
        Load();
    }

    public void Load()
    {
        Current = _storage.Load();
    }

    public void Save()
    {
        _storage.Save(Current);
    }

    public void Update(Action<AppSettings> update)
    {
        update(Current);
        Save();
    }
}
