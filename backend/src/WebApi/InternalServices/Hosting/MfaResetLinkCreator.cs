using Microsoft.Extensions.Options;
using UKPS.Api.Application.InternalServices.Hosting;

namespace UKPS.Api.WebApi.InternalServices.Hosting;

internal class MfaResetLinkCreator : IMfaResetLinkCreator
{
    private readonly HostingOptions _options;

    public MfaResetLinkCreator(IOptions<HostingOptions> options)
    {
        _options = options.Value;
    }

    public Uri GetMfaResetLink(string token)
    {
        return new Uri(_options.HostUri, $"/auth/account-recovery/reset-mfa?token={token}");
    }
}
