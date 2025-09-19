using API.Features.Games.Models;
using Microsoft.EntityFrameworkCore;

namespace API.Context
{
    public class MainContext : DbContext
    {
        public MainContext(DbContextOptions<MainContext> options) : base(options) { }

        public DbSet<Game> Games { get; set; }

        // The OnModelCreating method must be inside the DbContext class
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // Configure Game entity using Fluent API
            modelBuilder.Entity<Game>(entity =>
            {
                // Sets the primary key for the table.
                entity.HasKey(g => g.GameId);

                // Configures the Name property. It's required and has a max length of 100.
                entity.Property(g => g.Name)
                    .IsRequired()
                    .HasMaxLength(100);

                // Configures the ShortDescription property. It's optional with a max length of 500.
                entity.Property(g => g.ShortDescription)
                    .HasMaxLength(500);

                // Sets the specific database column type for DetailedDescription to NTEXT.
                entity.Property(g => g.DetailedDescription)
                    .HasColumnType("NTEXT");

                // Sets the specific database column type for Price.
                entity.Property(g => g.Price)
                    .HasColumnType("decimal(18, 2)");

                // Configures the Developer property. It's optional with a max length of 200.
                entity.Property(g => g.Developer)
                    .HasMaxLength(200);

                // Configures the Publisher property. It's optional with a max length of 200.
                entity.Property(g => g.Publisher)
                    .HasMaxLength(200);

                // Configures the Categories property. It's optional with a max length of 500.
                entity.Property(g => g.Categories)
                    .HasMaxLength(500);

                // Configures the Tags property. It's optional with a max length of 500.
                entity.Property(g => g.Tags)
                    .HasMaxLength(500);

                // Configures the HeaderImageUrl property. It's optional with a max length of 500.
                entity.Property(g => g.HeaderImageUrl)
                    .HasMaxLength(500);

                // Configures the BackgroundImageUrl property. It's optional with a max length of 500.
                entity.Property(g => g.BackgroundImage)
                    .HasMaxLength(500);
                    
                // Configures IsFeatured with its default value from the model.
                entity.Property(g => g.IsFeatured)
                    .HasDefaultValue(false);

                // Configures IsPublished with its default value from the model.
                entity.Property(g => g.IsPublished)
                    .HasDefaultValue(true);
            });
        }
    }
}