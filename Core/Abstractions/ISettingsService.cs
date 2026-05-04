using Recordiner.Core.Models;

namespace Recordiner.Core.Abstractions;

public interface ISettingsService
{
    AppSettings Current { get; }

    void Save();

    void Reload();
}
