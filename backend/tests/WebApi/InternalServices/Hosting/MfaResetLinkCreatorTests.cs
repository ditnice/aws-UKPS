using Microsoft.Extensions.Options;
using Shouldly;
using UKPS.Api.WebApi;
using UKPS.Api.WebApi.InternalServices.Hosting;

namespace UKPS.Api.Tests.WebApi.InternalServices.Hosting;

public class MfaResetLinkCreatorTests
{
    [Fact]
    public void GetMfaResetLink_ShouldReturnFrontendLinkContainingTheToken()
    {
        var creator = new MfaResetLinkCreator(
            Options.Create(new HostingOptions { HostUri = new Uri("https://frontend.example") })
        );

        creator
            .GetMfaResetLink("abc123")
            .ShouldBe(
                new Uri("https://frontend.example/auth/account-recovery/reset-mfa?token=abc123")
            );
    }
}
