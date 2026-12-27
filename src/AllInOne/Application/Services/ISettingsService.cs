using AllInOne.Domain.Settings;

namespace AllInOne.Application.Services;

public interface ISettingsService
{
    AppSettings Current { get; }
    void Load();
    void Save();
    void Update(Action<AppSettings> update);
}
