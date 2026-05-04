namespace Recordiner.Core.Abstractions;

/// <summary>
/// Tiny abstraction over the WPF Dispatcher so view models stay testable
/// and infrastructure code never needs a hard reference to System.Windows.
/// </summary>
public interface IUiDispatcher
{
    void Post(Action action);

    void Send(Action action);
}
