using Maintenance.Api.Graph;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Maintenance.Api.Tests.Graph;

public sealed class GraphSubscriptionHostedServiceTests
{
    [Fact]
    public async Task Execute_RenewsOnEveryTick()
    {
        var service = new CountingSubscriptionService(failFirst: 0);
        var hosted = CreateHostedService(service);

        await hosted.StartAsync(CancellationToken.None);
        await WaitUntilAsync(() => service.Calls >= 3, TimeSpan.FromSeconds(5));
        await hosted.StopAsync(CancellationToken.None);

        // 首轮立即执行 + 周期续订，确保订阅不会在 60 分钟过期后中断。
        Assert.True(service.Calls >= 3, $"实际调用 {service.Calls} 次");
        Assert.Equal(service.Calls, service.Successes);
    }

    [Fact]
    public async Task Execute_RetriesAfterFailure()
    {
        var service = new CountingSubscriptionService(failFirst: 1);
        var hosted = CreateHostedService(service);

        await hosted.StartAsync(CancellationToken.None);
        await WaitUntilAsync(() => service.Successes >= 1, TimeSpan.FromSeconds(5));
        await hosted.StopAsync(CancellationToken.None);

        // 首次失败只记 Warning，下一轮继续重试并成功。
        Assert.True(service.Calls >= 2, $"实际调用 {service.Calls} 次");
        Assert.True(service.Successes >= 1);
    }

    private static GraphSubscriptionHostedService CreateHostedService(IGraphSubscriptionService service) =>
        new(
            service,
            Options.Create(new GraphOptions()),
            NullLogger<GraphSubscriptionHostedService>.Instance,
            TimeSpan.FromMilliseconds(20));

    private static async Task WaitUntilAsync(Func<bool> condition, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (condition())
            {
                return;
            }

            await Task.Delay(10);
        }
    }

    private sealed class CountingSubscriptionService(int failFirst) : IGraphSubscriptionService
    {
        private int _calls;
        private int _successes;
        private int _failRemaining = failFirst;

        public int Calls => Volatile.Read(ref _calls);

        public int Successes => Volatile.Read(ref _successes);

        public Task<GraphSubscriptionInfo?> EnsureSubscriptionAsync(CancellationToken ct = default)
        {
            Interlocked.Increment(ref _calls);

            if (Interlocked.Decrement(ref _failRemaining) >= 0)
            {
                return Task.FromException<GraphSubscriptionInfo?>(
                    new InvalidOperationException("模拟订阅续订失败"));
            }

            Interlocked.Increment(ref _successes);
            return Task.FromResult<GraphSubscriptionInfo?>(new GraphSubscriptionInfo(
                "sub-1",
                "users/sender@contoso.com/events",
                DateTimeOffset.UtcNow.AddHours(1),
                "state-123"));
        }

        public Task<GraphSubscriptionInfo?> RenewSubscriptionAsync(
            string subscriptionId,
            CancellationToken ct = default) =>
            throw new NotSupportedException();
    }
}
