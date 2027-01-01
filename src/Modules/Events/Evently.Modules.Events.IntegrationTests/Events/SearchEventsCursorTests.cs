using Evently.Common.Domain;
using Evently.Modules.Events.Application.Categories.GetCategories;
using Evently.Modules.Events.Application.Categories.GetCategory;
using Evently.Modules.Events.Application.Categories.UpdateCategory;
using Evently.Modules.Events.Application.Events.GetEvent;
using Evently.Modules.Events.Application.Events.PublishEvent;
using Evently.Modules.Events.Application.Events.RescheduleEvent;
using Evently.Modules.Events.Application.Events.SearchEvents;
using Evently.Modules.Events.IntegrationTests.Abstractions;
using FluentAssertions;

namespace Evently.Modules.Events.IntegrationTests.Events;

public sealed class SearchEventsCursorTests : BaseIntegrationTest
{
    public SearchEventsCursorTests(IntegrationTestWebAppFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task SearchEvents_ShouldWalkAllPagesDeterministicallyViaCursor_WhenEventsShareStartTime()
    {
        Guid categoryId = await Sender.CreateCategoryAsync($"Cursor-{Guid.NewGuid():N}");
        DateTime sharedStart = DateTime.UtcNow.AddDays(30);
        // Truncate sub-microseconds to match PostgreSQL timestamp precision.
        sharedStart = new DateTime(sharedStart.Ticks - sharedStart.Ticks % 10, DateTimeKind.Utc);

        List<Guid> createdIds = [];
        for (int i = 0; i < 5; i++)
        {
            Guid eventId = await Sender.CreateEventAsync(categoryId, sharedStart);
            await Sender.CreateTicketTypeAsync(eventId);
            (await Sender.Send(new PublishEventCommand(eventId))).IsSuccess.Should().BeTrue();
            createdIds.Add(eventId);
        }

        List<Guid> walkedIds = [];
        string? cursor = null;
        int pages = 0;

        do
        {
            pages++;
            Result<SearchEventsResponse> page = await Sender.Send(
                new SearchEventsQuery(categoryId, null, null, Page: 1, PageSize: 2, Cursor: cursor));

            page.IsSuccess.Should().BeTrue();
            walkedIds.AddRange(page.Value.Events.Select(e => e.Id));
            cursor = page.Value.NextCursor;

            if (!page.Value.HasNextPage)
            {
                cursor.Should().BeNull();
                break;
            }
        }
        while (pages < 10);

        walkedIds.Should().HaveCount(5);
        walkedIds.Should().OnlyHaveUniqueItems();
        walkedIds.Should().BeEquivalentTo(createdIds);
        walkedIds.Should().BeInAscendingOrder();
    }

    [Fact]
    public async Task SearchEvents_ShouldReturnFailure_WhenCursorIsMalformed()
    {
        Result<SearchEventsResponse> result = await Sender.Send(
            new SearchEventsQuery(null, null, null, Page: 1, PageSize: 10, Cursor: "!!!invalid!!!"));

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Events.InvalidCursor");
    }

    [Fact]
    public async Task CachedQueries_ShouldReflectImmediateWrites_AfterCacheInvalidation()
    {
        Guid categoryId = await Sender.CreateCategoryAsync("OriginalCategory");

        Result<IReadOnlyCollection<CategoryResponse>> firstCategories = await Sender.Send(new GetCategoriesQuery());
        firstCategories.IsSuccess.Should().BeTrue();
        firstCategories.Value.Should().Contain(c => c.Id == categoryId && c.Name == "OriginalCategory");

        (await Sender.Send(new UpdateCategoryCommand(categoryId, "UpdatedCategory"))).IsSuccess.Should().BeTrue();

        Result<IReadOnlyCollection<CategoryResponse>> updatedCategories = await Sender.Send(new GetCategoriesQuery());
        updatedCategories.IsSuccess.Should().BeTrue();
        updatedCategories.Value.Should().Contain(c => c.Id == categoryId && c.Name == "UpdatedCategory");

        DateTime initialStart = DateTime.UtcNow.AddDays(5);
        Guid eventId = await Sender.CreateEventAsync(categoryId, initialStart);

        Result<EventResponse> cachedEvent = await Sender.Send(new GetEventQuery(eventId));
        cachedEvent.IsSuccess.Should().BeTrue();

        DateTime rescheduledStart = DateTime.UtcNow.AddDays(10);
        (await Sender.Send(new RescheduleEventCommand(eventId, rescheduledStart, null))).IsSuccess.Should().BeTrue();

        Result<EventResponse> refreshedEvent = await Sender.Send(new GetEventQuery(eventId));
        refreshedEvent.IsSuccess.Should().BeTrue();
        refreshedEvent.Value.StartsAtUtc.Should().BeCloseTo(rescheduledStart, TimeSpan.FromSeconds(1));
    }
}
