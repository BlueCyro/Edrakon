namespace Edrakon.Headsets;


public interface IHeadset : IDisposable
{
    public void Initialize();
    public Task Run();
    public void Stop();
}
