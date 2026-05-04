using Microsoft.Extensions.Logging;
using Recordiner.Core.Abstractions;
using Recordiner.Core.Models;

namespace Recordiner.Infrastructure.Audio;

public sealed class NAudioRecorderFactory : IAudioRecorderFactory
{
    private readonly ILoggerFactory _loggerFactory;

    public NAudioRecorderFactory(ILoggerFactory loggerFactory)
    {
        _loggerFactory = loggerFactory;
    }

    public IAudioRecorder Create(AudioDevice device, string outputFile, AppSettings settings)
        => new NAudioRecorder(device, outputFile, settings, _loggerFactory.CreateLogger<NAudioRecorder>());
}
