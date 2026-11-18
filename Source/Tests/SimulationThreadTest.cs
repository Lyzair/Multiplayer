using Multiplayer.Client.Desyncs;

namespace Tests;

[NonParallelizable]
public class SimulationThreadTest
{
    [TearDown]
    public void Release() => SimulationThread.Release();

    private static bool IsCurrentOnWorker()
    {
        bool result = true;
        var worker = new Thread(() => result = SimulationThread.IsCurrent);
        worker.Start();
        worker.Join();
        return result;
    }

    [Test]
    public void UnclaimedAllowsEveryThread()
    {
        Assert.That(SimulationThread.IsCurrent, Is.True);
        Assert.That(IsCurrentOnWorker(), Is.True);
    }

    [Test]
    public void ClaimedAllowsOnlyTheClaimingThread()
    {
        SimulationThread.Claim();

        Assert.That(SimulationThread.IsCurrent, Is.True);
        Assert.That(IsCurrentOnWorker(), Is.False, "a worker thread (e.g. Map Preview's generator) must not record desync traces");
    }
}
