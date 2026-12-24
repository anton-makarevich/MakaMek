using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Sanet.MakaMek.Core.Models.Units.Pilots;
using Shouldly;

namespace Sanet.MakaMek.Core.Tests.Models.Units.Pilots;

public class PilotProviderTests
{
    private static readonly Func<int, int> IdentityShuffle = count => count - 1;

    [Fact]
    public void CreatePilot_ParsesTrimmedLines_SkipsBomBlankAndComments_AndSplitsOnFirstWhitespace()
    {
        const string content =
            "\uFEFF  John Doe  \r\n" +
            "# comment\r\n" +
            "\r\n" +
            "   \r\n" +
            "Jane   Van Buren\r\n" +
            "Solo\r\n" +
            "JOHN doe\r\n";
        var sut = CreateSut(content, nextIndex: IdentityShuffle);

        var first = sut.CreatePilot();
        var second = sut.CreatePilot();
        var third = sut.CreatePilot();

        first.FirstName.ShouldBe("John");
        first.LastName.ShouldBe("Doe");
        second.FirstName.ShouldBe("Jane");
        second.LastName.ShouldBe("Van Buren");
        third.FirstName.ShouldBe("Solo");
        third.LastName.ShouldBe(string.Empty);
    }

    [Fact]
    public void CreatePilot_DeduplicatesNamesCaseInsensitively()
    {
        const string content = "John Doe\njohn doe\nJOHN DOE\nJane Smith\n";
        var sut = CreateSut(content, nextIndex: IdentityShuffle);

        sut.CreatePilot().FirstName.ShouldBe("John");
        sut.CreatePilot().FirstName.ShouldBe("Jane");
        var fallback = sut.CreatePilot();

        fallback.FirstName.ShouldBe("MechWarrior");
        fallback.LastName.ShouldBe(string.Empty);
    }

    [Fact]
    public void CreatePilot_ReturnsEachNameOnceBeforeExhaustion()
    {
        var sut = CreateSut("Alpha One\nBeta Two\nGamma Three\n", nextIndex: IdentityShuffle);

        var names = Enumerable.Range(0, 3)
            .Select(_ =>
            {
                var pilot = sut.CreatePilot();
                return $"{pilot.FirstName} {pilot.LastName}";
            })
            .ToList();

        names.ShouldBe(["Alpha One", "Beta Two", "Gamma Three"]);
    }

    [Fact]
    public void CreatePilot_ReturnsDefaultSkillsHealthAndUniqueIds()
    {
        var sut = CreateSut("Alpha One\nBeta Two\n", nextIndex: IdentityShuffle);

        var first = sut.CreatePilot();
        var second = sut.CreatePilot();

        foreach (var pilot in new[] { first, second })
        {
            pilot.Gunnery.ShouldBe(4);
            pilot.Piloting.ShouldBe(5);
            pilot.Health.ShouldBe(6);
            pilot.Injuries.ShouldBe(0);
            pilot.IsConscious.ShouldBeTrue();
            pilot.UnconsciousInTurn.ShouldBeNull();
            pilot.Id.ShouldNotBe(Guid.Empty);
        }

        first.Id.ShouldNotBe(second.Id);
    }

    [Fact]
    public void CreatePilot_WhenExhausted_ReturnsMechWarriorDefault_AndLogsWarningOnce()
    {
        var logger = Substitute.For<ILogger<PilotProvider>>();
        var sut = CreateSut("Alpha One\n", logger, IdentityShuffle);

        sut.CreatePilot().FirstName.ShouldBe("Alpha");

        var firstFallback = sut.CreatePilot();
        var secondFallback = sut.CreatePilot();

        firstFallback.FirstName.ShouldBe("MechWarrior");
        firstFallback.LastName.ShouldBe(string.Empty);
        secondFallback.FirstName.ShouldBe("MechWarrior");
        secondFallback.LastName.ShouldBe(string.Empty);
        logger.Received(1).Log(
            LogLevel.Warning,
            Arg.Any<EventId>(),
            Arg.Any<object>(),
            Arg.Any<Exception?>(),
            Arg.Any<Func<object, Exception?, string>>());
    }

    [Fact]
    public void CreatePilot_WhenStreamIsMissing_ReturnsMechWarriorDefault_AndLogsWarningOnce()
    {
        var logger = Substitute.For<ILogger<PilotProvider>>();
        var sut = new PilotProvider(() => null, logger, IdentityShuffle);

        var first = sut.CreatePilot();
        var second = sut.CreatePilot();

        first.FirstName.ShouldBe("MechWarrior");
        first.LastName.ShouldBe(string.Empty);
        second.FirstName.ShouldBe("MechWarrior");
        second.LastName.ShouldBe(string.Empty);
        logger.Received(1).Log(
            LogLevel.Warning,
            Arg.Any<EventId>(),
            Arg.Any<object>(),
            Arg.Any<Exception?>(),
            Arg.Any<Func<object, Exception?, string>>());
    }

    [Fact]
    public void CreatePilot_WhenStreamHasNoUsableNames_ReturnsMechWarriorDefault_AndLogsWarningOnce()
    {
        var logger = Substitute.For<ILogger<PilotProvider>>();
        var sut = CreateSut("\r\n# only a comment\r\n   \r\n", logger, IdentityShuffle);

        var first = sut.CreatePilot();
        var second = sut.CreatePilot();

        first.FirstName.ShouldBe("MechWarrior");
        first.LastName.ShouldBe(string.Empty);
        second.FirstName.ShouldBe("MechWarrior");
        second.LastName.ShouldBe(string.Empty);
        logger.Received(1).Log(
            LogLevel.Warning,
            Arg.Any<EventId>(),
            Arg.Any<object>(),
            Arg.Any<Exception?>(),
            Arg.Any<Func<object, Exception?, string>>());
    }

    [Fact]
    public void CreatePilot_ShufflesOnceUsingInjectedIndexSource()
    {
        var indexCounts = new List<int>();
        var indices = new Queue<int>([1, 0, 1]);
        var streamOpenCount = 0;
        var bytes = Encoding.UTF8.GetBytes("Alpha One\nBeta Two\nGamma Three\nDelta Four\n");
        var sut = new PilotProvider(
            () =>
            {
                streamOpenCount++;
                return new MemoryStream(bytes);
            },
            NullLogger<PilotProvider>.Instance,
            count =>
            {
                indexCounts.Add(count);
                return indices.Dequeue();
            });

        var names = Enumerable.Range(0, 4)
            .Select(_ =>
            {
                var pilot = sut.CreatePilot();
                return $"{pilot.FirstName} {pilot.LastName}";
            })
            .ToList();

        names.ShouldBe(["Gamma Three", "Delta Four", "Alpha One", "Beta Two"]);
        indexCounts.ShouldBe([4, 3, 2]);
        streamOpenCount.ShouldBe(1);
    }

    [Fact]
    public void PublicConstructor_WithDefaultShuffle_DrawsEachNameOnceBeforeFallback()
    {
        const string content = "Alpha One\nBeta Two\nGamma Three\n";
        var logger = Substitute.For<ILogger<PilotProvider>>();
        var sut = new PilotProvider(
            () => new MemoryStream(Encoding.UTF8.GetBytes(content)),
            logger);

        var pilots = Enumerable.Range(0, 3)
            .Select(_ => sut.CreatePilot())
            .ToList();
        var names = pilots.Select(p => $"{p.FirstName} {p.LastName}").ToList();

        names.ShouldBeUnique();
        names.ShouldBe(["Alpha One", "Beta Two", "Gamma Three"], ignoreOrder: true);

        var fallback = sut.CreatePilot();
        fallback.FirstName.ShouldBe("MechWarrior");
        fallback.LastName.ShouldBe(string.Empty);
        logger.Received(1).Log(
            LogLevel.Warning,
            Arg.Any<EventId>(),
            Arg.Any<object>(),
            Arg.Any<Exception?>(),
            Arg.Any<Func<object, Exception?, string>>());
    }

    [Fact]
    public void PublicConstructor_WhenNamesStreamIsNull_LogsFallbackOnce()
    {
        var logger = Substitute.For<ILogger<PilotProvider>>();
        var sut = new PilotProvider(() => null, logger);

        var first = sut.CreatePilot();
        var second = sut.CreatePilot();

        first.FirstName.ShouldBe("MechWarrior");
        first.LastName.ShouldBe(string.Empty);
        second.FirstName.ShouldBe("MechWarrior");
        second.LastName.ShouldBe(string.Empty);

        logger.Received(1).Log(
            LogLevel.Warning,
            Arg.Any<EventId>(),
            Arg.Any<object>(),
            Arg.Any<Exception?>(),
            Arg.Any<Func<object, Exception?, string>>());
    }

    private static PilotProvider CreateSut(
        string content,
        ILogger<PilotProvider>? logger = null,
        Func<int, int>? nextIndex = null) =>
        new(
            () => new MemoryStream(Encoding.UTF8.GetBytes(content)),
            logger ?? NullLogger<PilotProvider>.Instance,
            nextIndex ?? (count => Random.Shared.Next(count)));
}
