namespace T3CodeAdmin.Services;

public interface IProcessManager
{
    event EventHandler<string>? OutputReceived;
    event EventHandler<string>? ErrorReceived;

    bool IsT3Running();
    Task StartT3Async();
    Task StopT3Async();
    Task<string> UpdateT3Async();
    void Dispose();
}
