using Evently.Modules.Events.Domain.Categories;
using Evently.Modules.Events.Domain.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Evently.Modules.Events.Infrastructure.Events;

internal sealed class EventConfiguration : IEntityTypeConfiguration<Event>
{
    public void Configure(EntityTypeBuilder<Event> builder)
    {
        builder.HasOne<Category>().WithMany();

        builder.HasIndex(e => new { e.Status, e.StartsAtUtc, e.Id });

        builder.HasIndex(e => new { e.Status, e.CategoryId, e.StartsAtUtc, e.Id });
    }
}
