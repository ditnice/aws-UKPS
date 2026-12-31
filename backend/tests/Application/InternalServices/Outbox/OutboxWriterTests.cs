using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Application.InternalServices.Outbox;
using UKPS.Api.Application.Organisations;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Entities.Outbox;
using UKPS.Api.Persistence.Enums;
using UKPS.Api.Tests.Utilities.Fixtures;
using UKPS.Api.Tests.Utilities.Harnesses;

namespace UKPS.Api.Tests.Application.InternalServices.Outbox;

[Collection(DatabaseCollection.Name)]
public class OutboxWriterTests(PostgresFixture fixture) : DatabaseTestBase(fixture)
{
    private static readonly DateTime _now = new(2026, 9, 1, 16, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task AddEmails_WhenTheCallerSaves_ShouldStoreAnEmailThatCanBeReadBack()
    {
        IOutbox outbox = NewOutbox();
        SendEmailCommand command = NewCommand(CognitoUsername.GenerateNew());

        await outbox.AddEmails(
            OutboxEntityKey.ForRecord(12),
            [command],
            TestContext.Current.CancellationToken
        );
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        OutboxMessage message = await Context
            .OutboxMessages.AsNoTracking()
            .SingleAsync(TestContext.Current.CancellationToken);
        message.Type.ShouldBe("SendEmail");
        message.EntityKey.ShouldBe("record:12");
        message.CreatedAt.ShouldBe(_now);
        message.NextAttemptAt.ShouldBe(_now);
        message.AttemptCount.ShouldBe(0);
        message.LockedUntil.ShouldBeNull();
        message.FailedAt.ShouldBeNull();
        SendEmailCommand stored = JsonSerializer.Deserialize<SendEmailCommand>(message.Data)!;
        JsonSerializer.Serialize(stored).ShouldBe(JsonSerializer.Serialize(command));
    }

    [Fact]
    public async Task AddEmails_WhenTheTransactionRollsBack_ShouldStoreNothing()
    {
        IOutbox outbox = NewOutbox();
        await using (
            var transaction = await Context.Database.BeginTransactionAsync(
                TestContext.Current.CancellationToken
            )
        )
        {
            await outbox.AddEmails(
                OutboxEntityKey.ForRecord(12),
                [NewCommand(CognitoUsername.GenerateNew())],
                TestContext.Current.CancellationToken
            );
            await Context.SaveChangesAsync(TestContext.Current.CancellationToken);
            await transaction.RollbackAsync(TestContext.Current.CancellationToken);
        }

        bool any = await Context.OutboxMessages.AnyAsync(TestContext.Current.CancellationToken);
        any.ShouldBeFalse();
    }

    [Fact]
    public async Task AddEmails_ShouldNumberMessagesInTheOrderTheyWereAdded()
    {
        IOutbox outbox = NewOutbox();
        CognitoUsername[] recipients =
        [
            .. Enumerable.Range(0, 5).Select(_ => CognitoUsername.GenerateNew()),
        ];

        await outbox.AddEmails(
            OutboxEntityKey.ForRecord(12),
            [.. recipients.Select(x => NewCommand(x))],
            TestContext.Current.CancellationToken
        );
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        List<string> stored = await Context
            .OutboxMessages.AsNoTracking()
            .OrderBy(x => x.Sequence)
            .Select(x => x.Data)
            .ToListAsync(TestContext.Current.CancellationToken);
        stored
            .Select(x => JsonSerializer.Deserialize<SendEmailCommand>(x)!.PersonIdentifier.Username)
            .ShouldBe(recipients.Select(x => (CognitoUsername?)x));
    }

    [Fact]
    public async Task DeleteEmailsTo_ShouldDeleteOnlyEmailsToTheGivenPeople()
    {
        IOutbox outbox = NewOutbox();
        CognitoUsername removed = CognitoUsername.GenerateNew();
        PersonIdentifier registration = PersonIdentifier.FromRegistrationId(1);
        // Shares a prefix with the registration above, so must not be matched by it.
        PersonIdentifier otherRegistration = PersonIdentifier.FromRegistrationId(10);
        await outbox.AddEmails(
            OutboxEntityKey.ForRecord(1),
            [NewCommand(removed)],
            TestContext.Current.CancellationToken
        );
        await outbox.AddEmails(
            OutboxEntityKey.ForUserRegistration(1),
            [NewCommand(registration)],
            TestContext.Current.CancellationToken
        );
        await outbox.AddEmails(
            OutboxEntityKey.ForUserRegistration(10),
            [NewCommand(otherRegistration)],
            TestContext.Current.CancellationToken
        );
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        await outbox.DeleteEmailsTo([removed, registration], TestContext.Current.CancellationToken);

        OutboxMessage remaining = await Context
            .OutboxMessages.AsNoTracking()
            .SingleAsync(TestContext.Current.CancellationToken);
        remaining.EntityKey.ShouldBe("user-registration:10");
    }

    [Fact]
    public void EntityKeys_ShouldKeepTheirStoredFormat()
    {
        OutboxEntityKey.ForUser(1).ToString().ShouldBe("user:1");
        OutboxEntityKey.ForRecord(1).ToString().ShouldBe("record:1");
        OutboxEntityKey.ForUserRegistration(1).ToString().ShouldBe("user-registration:1");
        OutboxEntityKey
            .ForOrganisationRegistration(1)
            .ToString()
            .ShouldBe("organisation-registration:1");
    }

    [Fact]
    public async Task DrainSignal_WhenNotifiedSeveralTimes_ShouldWakeTheDrainOnce()
    {
        using var signal = new OutboxDrainSignal();

        signal.Notify();
        signal.Notify();

        (await signal.Wait(TimeSpan.Zero, TestContext.Current.CancellationToken)).ShouldBeTrue();
        (await signal.Wait(TimeSpan.Zero, TestContext.Current.CancellationToken)).ShouldBeFalse();
    }

    private IOutbox NewOutbox() =>
        new ServiceTestHarness<IOutbox>(Context).UpdateCurrentTime(_now).Service;

    private static SendEmailCommand NewCommand(PersonIdentifier recipient) =>
        new()
        {
            PersonIdentifier = recipient,
            RecipientAddress = "person@example.com",
            Email = new UserRegisterEmail { OrganisationName = "Acme" },
            RelatedEntity = new(EmailRelatedEntityType.Record, 12),
        };
}
