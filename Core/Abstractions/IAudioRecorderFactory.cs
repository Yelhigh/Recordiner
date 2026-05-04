using Recordiner.Core.Models;

namespace Recordiner.Core.Abstractions;

public interface IAudioRecorderFactory
{
    IAudioRecorder Create(AudioDevice device, string outputFile, AppSettings settings);
}
