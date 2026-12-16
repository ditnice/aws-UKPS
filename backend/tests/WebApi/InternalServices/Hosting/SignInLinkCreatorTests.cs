using Microsoft.Extensions.Options;
using Shouldly;
using UKPS.Api.WebApi;
using UKPS.Api.WebApi.InternalServices.Hosting;

namespace UKPS.Api.Tests.WebApi.InternalServices.Hosting;

public class SignInLinkCreatorTests
{
    [Fact]
    public void GetSignInLink_ShouldReturnFrontendSignInLink()
    {
        var creator = new SignInLinkCreator(
            Options.Create(new HostingOptions { HostUri = new Uri("https://frontend.example") })
        );

        Uri signInLink = creator.GetSignInLink();

        signInLink.ShouldBe(new Uri("https://frontend.example/auth/sign-in"));
    }
}
