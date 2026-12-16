using Microsoft.Extensions.Options;
using UKPS.Api.Application.InternalServices.Hosting;

namespace UKPS.Api.WebApi.InternalServices.Hosting;

internal class SignInLinkCreator : ISignInLinkCreator
{
    private readonly HostingOptions _options;

    public SignInLinkCreator(IOptions<HostingOptions> options)
    {
        _options = options.Value;
    }

    public Uri GetSignInLink()
    {
        return new Uri(_options.HostUri, "/auth/sign-in");
    }
}
