using Evently.Common.Application.MultiTenancy;
using MassTransit;

namespace Evently.Common.Infrastructure.MultiTenancy;

internal static class TenantMessageHeaders
{
    internal const string TenantId = "X-Tenant-Id";
}

internal sealed class TenantPublishFilter<T>(ITenantContext? tenantContext = null)
    : IFilter<PublishContext<T>>
    where T : class
{
    public Task Send(PublishContext<T> context, IPipe<PublishContext<T>> next)
    {
        if (tenantContext?.HasTenant == true)
        {
            context.Headers.Set(TenantMessageHeaders.TenantId, tenantContext.TenantId);
        }

        return next.Send(context);
    }

    public void Probe(ProbeContext context)
    {
        context.CreateFilterScope("tenant-publish");
    }
}

internal sealed class TenantSendFilter<T>(ITenantContext? tenantContext = null)
    : IFilter<SendContext<T>>
    where T : class
{
    public Task Send(SendContext<T> context, IPipe<SendContext<T>> next)
    {
        if (tenantContext?.HasTenant == true)
        {
            context.Headers.Set(TenantMessageHeaders.TenantId, tenantContext.TenantId);
        }

        return next.Send(context);
    }

    public void Probe(ProbeContext context)
    {
        context.CreateFilterScope("tenant-send");
    }
}

internal sealed class TenantConsumeFilter<T>(ITenantContextSetter? tenantContextSetter = null)
    : IFilter<ConsumeContext<T>>
    where T : class
{
    public async Task Send(ConsumeContext<T> context, IPipe<ConsumeContext<T>> next)
    {
        string? tenantId = context.Headers.Get<string>(TenantMessageHeaders.TenantId);

        if (tenantContextSetter is not null && !string.IsNullOrWhiteSpace(tenantId))
        {
            using IDisposable _ = tenantContextSetter.SetTenant(tenantId);
            await next.Send(context);
            return;
        }

        await next.Send(context);
    }

    public void Probe(ProbeContext context)
    {
        context.CreateFilterScope("tenant-consume");
    }
}
