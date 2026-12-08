using Amazon.SimpleEmailV2;
using Amazon.SimpleEmailV2.Model;
using Bogus;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Shouldly;
using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Application.InternalServices.Temporal;
using UKPS.Api.Application.Users;
using UKPS.Api.Persistence.Entities.Email;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Enums;
using UKPS.Api.Tests.Utilities.Fixtures;
using UKPS.Api.Tests.Utilities.Harnesses;
using UKPS.Api.Tests.Utilities.MockInternalServices;

namespace UKPS.Api.Tests.Application.InternalServices.Communication;

[Collection(DatabaseCollection.Name)]
public class EmailServiceTests : DatabaseTestBase
{
    private readonly EmailQueueProcessor _processor;
    private readonly IEmailService _sut;
    private readonly MockAwsSimpleQueueServer _mockAwsSqs;
    private readonly IAmazonSimpleEmailServiceV2 _mockEmailService;

    public MockLoggerProvider Logs { get; } = new();

    private readonly string _fromAddress = "examplefromaddress@email.com";
    private readonly string _helpDeskAddress = "examplehelpdesk@email.com";
    private readonly string _sesMessageId = "123";
    private readonly DateTime _currentTime = new(2026, 12, 7, 9, 30, 0, DateTimeKind.Utc);

    private readonly SendEmailCommand _validEmailCommand = new SendEmailCommandFaker().Generate();

    public EmailServiceTests(PostgresFixture fixture)
        : base(fixture)
    {
        _mockAwsSqs = new MockAwsSimpleQueueServer();
        _mockEmailService = Substitute.For<IAmazonSimpleEmailServiceV2>();
        _mockEmailService
            .SendEmailAsync(Arg.Any<SendEmailRequest>(), Arg.Any<CancellationToken>())
            .Returns(new SendEmailResponse() { MessageId = _sesMessageId });

        (_processor, _sut) = CreateServices();
    }

    private (EmailQueueProcessor Processor, IEmailService Sut) CreateServices(
        string? testingEmailAddress = null,
        params IInterceptor[] interceptors
    )
    {
        var serviceCollection = new ServiceCollection()
            .AddSingleton(_ =>
                Options.Create(
                    new EmailOptions()
                    {
                        FromAddress = _fromAddress,
                        HelpDeskAddress = _helpDeskAddress,
                        QueueUrl = "https://sqs.us-east-1.amazonaws.com/123456789012/my-queue",
                        TestingEmailAddress = testingEmailAddress,
                    }
                )
            )
            .AddEmailServices()
            .AddTransient(_ => _mockEmailService)
            .AddSingleton(_ => _mockAwsSqs.Mock)
            .AddScoped(_ => Fixture.CreateContext(interceptors))
            .AddSingleton<IDateTimeProvider>(new FakeDateTimeProvider(_currentTime))
            .AddLogging(x => x.AddProvider(Logs));

        var serviceProvider = serviceCollection.BuildServiceProvider();
        return (
            serviceProvider.GetRequiredService<EmailQueueProcessor>(),
            serviceProvider.GetRequiredService<IEmailService>()
        );
    }

    [Fact]
    public async Task SendEmail_ShouldSendAnEmailViaSes()
    {
        var htmlContent = _validEmailCommand.Email.GetHtmlContent(
            new EmailContextData { HelpDeskEmail = _helpDeskAddress }
        );
        await _sut.SendEmail(_validEmailCommand, TestContext.Current.CancellationToken);
        await _processor.ProcessEmailQueue(TestContext.Current.CancellationToken);

        await _mockEmailService
            .Received(1)
            .SendEmailAsync(
                Arg.Is<SendEmailRequest>(x =>
                    x.FromEmailAddress == _fromAddress
                    && x.Destination.ToAddresses.Single() == _validEmailCommand.RecipientAddress
                    && x.Content.Simple.Subject.Data == _validEmailCommand.Email.Subject
                    && x.Content.Simple.Body.Html.Data.Contains(htmlContent)
                ),
                Arg.Any<CancellationToken>()
            );

        AssertUserEmailNotLogged(_validEmailCommand.RecipientAddress);
    }

    [Fact]
    public async Task SendEmail_OnSuccess_DeleteMessage()
    {
        await _sut.SendEmail(_validEmailCommand, TestContext.Current.CancellationToken);
        await _processor.ProcessEmailQueue(TestContext.Current.CancellationToken);

        _mockAwsSqs.Messages.Count().ShouldBe(0);
        _mockAwsSqs.DeletedMessages.Count().ShouldBe(1);
    }

    [Fact]
    public async Task SendEmail_OnExceptionFromService_ShouldNotDeleteMessage()
    {
        var exception = new InvalidOperationException("Test Exception");
        _mockEmailService
            .SendEmailAsync(Arg.Any<SendEmailRequest>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(exception);

        await _sut.SendEmail(_validEmailCommand, TestContext.Current.CancellationToken);
        await _processor.ProcessEmailQueue(TestContext.Current.CancellationToken);
        _mockAwsSqs.Messages.Count().ShouldBe(1);

        AssertUserEmailNotLogged(_validEmailCommand.RecipientAddress);
    }

    [Fact]
    public async Task SendEmails_ShouldQueueOneMessagePerCommandInASingleBatch()
    {
        List<SendEmailCommand> commands = new SendEmailCommandFaker().Generate(3);

        await _sut.SendEmails(commands, TestContext.Current.CancellationToken);

        _mockAwsSqs.BatchRequestCount.ShouldBe(1);
        _mockAwsSqs.Messages.Count().ShouldBe(3);
    }

    [Fact]
    public async Task SendEmails_WhenThereAreMoreThanTenCommands_ShouldSendSeveralBatches()
    {
        List<SendEmailCommand> commands = new SendEmailCommandFaker().Generate(25);

        await _sut.SendEmails(commands, TestContext.Current.CancellationToken);

        _mockAwsSqs.BatchRequestCount.ShouldBe(3);
        _mockAwsSqs.Messages.Count().ShouldBe(25);
    }

    [Fact]
    public async Task SendEmails_WhenSqsReportsFailedEntries_ShouldThrowAfterTryingEveryBatch()
    {
        _mockAwsSqs.FailBatchEntries = true;
        List<SendEmailCommand> commands = new SendEmailCommandFaker().Generate(25);

        await Should.ThrowAsync<InvalidOperationException>(() =>
            _sut.SendEmails(commands, TestContext.Current.CancellationToken)
        );

        _mockAwsSqs.BatchRequestCount.ShouldBe(3);
        _mockAwsSqs.Messages.ShouldBeEmpty();
    }

    [Fact]
    public async Task SendEmail_OnSuccess_ShouldAuditTheSentEmail()
    {
        SendEmailCommand command = _validEmailCommand with
        {
            RelatedEntity = new EmailRelatedEntity(EmailRelatedEntityType.Organisation, 42),
        };

        await _sut.SendEmail(command, TestContext.Current.CancellationToken);
        await _processor.ProcessEmailQueue(TestContext.Current.CancellationToken);

        EmailAudit audit = (
            await Context.EmailAudits.ToListAsync(TestContext.Current.CancellationToken)
        ).ShouldHaveSingleItem();
        audit.TemplateId.ShouldBe((int)EmailTemplateType.AccountSetupInvitedByChampion);
        audit.Subject.ShouldBe(command.Email.Subject);
        audit.RecipientAddress.ShouldBe(command.RecipientAddress);
        audit.RecipientIdentifier.ShouldBe(command.PersonIdentifier.ToString());
        audit.SesMessageId.ShouldBe(_sesMessageId);
        audit.SentAt.ShouldBe(_currentTime);
        audit.RelatedEntityType.ShouldBe(EmailRelatedEntityType.Organisation);
        audit.RelatedEntityId.ShouldBe(42);
    }

    [Fact]
    public async Task SendEmail_WhenShutdownStartsAfterSesAcceptsTheEmail_ShouldStillAuditAndDelete()
    {
        using var shutdown = new CancellationTokenSource();
        _mockEmailService
            .SendEmailAsync(Arg.Any<SendEmailRequest>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                shutdown.Cancel();
                return new SendEmailResponse() { MessageId = _sesMessageId };
            });

        await _sut.SendEmail(_validEmailCommand, TestContext.Current.CancellationToken);
        await _processor.ProcessEmailQueue(shutdown.Token);

        (await Context.EmailAudits.CountAsync(TestContext.Current.CancellationToken)).ShouldBe(1);
        await _mockAwsSqs
            .Mock.Received(1)
            .DeleteMessageAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Is<CancellationToken>(t => !t.IsCancellationRequested)
            );
    }

    [Fact]
    public async Task SendEmail_WithTestingAddress_ShouldOnlyAuditTheRecipient()
    {
        (EmailQueueProcessor processor, IEmailService sut) = CreateServices(
            testingEmailAddress: "testing@email.com"
        );

        await sut.SendEmail(_validEmailCommand, TestContext.Current.CancellationToken);
        await processor.ProcessEmailQueue(TestContext.Current.CancellationToken);

        EmailAudit audit = (
            await Context.EmailAudits.ToListAsync(TestContext.Current.CancellationToken)
        ).ShouldHaveSingleItem();
        audit.RecipientAddress.ShouldBe(_validEmailCommand.RecipientAddress);
    }

    [Fact]
    public async Task SendEmail_OnExceptionFromService_ShouldNotAudit()
    {
        _mockEmailService
            .SendEmailAsync(Arg.Any<SendEmailRequest>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("Test Exception"));

        await _sut.SendEmail(_validEmailCommand, TestContext.Current.CancellationToken);
        await _processor.ProcessEmailQueue(TestContext.Current.CancellationToken);

        (await Context.EmailAudits.AnyAsync(TestContext.Current.CancellationToken)).ShouldBeFalse();
    }

    [Fact]
    public async Task SendEmail_WhenAuditFails_ShouldStillDeleteTheMessageAndLogTheFailure()
    {
        (EmailQueueProcessor processor, IEmailService sut) = CreateServices(
            interceptors: new FailingSaveChangesInterceptor()
        );

        await sut.SendEmail(_validEmailCommand, TestContext.Current.CancellationToken);
        await processor.ProcessEmailQueue(TestContext.Current.CancellationToken);

        _mockAwsSqs.DeletedMessages.Count().ShouldBe(1);
        (await Context.EmailAudits.AnyAsync(TestContext.Current.CancellationToken)).ShouldBeFalse();
        Logs.Entries.ShouldContain(e =>
            e.LogLevel == LogLevel.Error && e.Message.Contains("could not be audited")
        );
        AssertUserEmailNotLogged(_validEmailCommand.RecipientAddress);
    }

    private void AssertUserEmailNotLogged(string userEmail)
    {
        foreach (var logMessage in Logs.Entries)
        {
            logMessage.Message.ShouldNotContain(userEmail, caseSensitivity: Case.Insensitive);
        }
    }

    private sealed class SendEmailCommandFaker : Faker<SendEmailCommand>
    {
        public SendEmailCommandFaker()
        {
            StrictMode(true);
            RuleFor(
                x => x.PersonIdentifier,
                f => new CognitoUsername() { Value = f.Random.Guid().ToString() }
            );
            RuleFor(x => x.RecipientAddress, f => f.Internet.Email());
            RuleFor(
                x => x.Email,
                f => new UserSignUpRequestEmail() { Link = new Uri(f.Internet.Url()) }
            );
            Ignore(x => x.RelatedEntity);
        }
    }

    private sealed class FailingSaveChangesInterceptor : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        ) => throw new DbUpdateException("Simulated audit failure.");
    }
}
