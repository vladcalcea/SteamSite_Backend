using API.Features.Games.Models;
using API.Features.Users.Models;
using API.Features.Friends.Models;
using Microsoft.EntityFrameworkCore;

namespace API.Context
{
    public class MainContext : DbContext
    {
        public MainContext(DbContextOptions<MainContext> options) : base(options) { }

        public DbSet<Game> Games { get; set; }
        public DbSet<UserModel> Users { get; set; }
        public DbSet<UserGame> UserGames { get; set; }
        
        public DbSet<Friendship> Friendships { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<Friendship>()
                .HasOne(f => f.User)
                .WithMany()
                .HasForeignKey(f => f.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Friendship>()
                .HasOne(f => f.Friend)
                .WithMany()
                .HasForeignKey(f => f.FriendId)
                .OnDelete(DeleteBehavior.Restrict);
            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<UserModel>(entity =>
            {
                entity.HasKey(u => u.Id);
                entity.Property(u => u.Username).IsRequired().HasMaxLength(100);
                entity.Property(u => u.Email).IsRequired().HasMaxLength(200);
                entity.Property(u => u.Bio).HasMaxLength(1000);
                entity.Property(u => u.PasswordHash).IsRequired().HasMaxLength(1000);  
                entity.Property(u => u.Role).HasMaxLength(50).HasDefaultValue("User"); 
            });

            modelBuilder.Entity<UserGame>(entity =>
            {
                entity.HasKey(ug => ug.Id);
                entity.HasOne(ug => ug.User)
                      .WithMany(u => u.UserGames)
                      .HasForeignKey(ug => ug.UserId);
                entity.HasOne(ug => ug.Game)
                      .WithMany()
                      .HasForeignKey(ug => ug.GameId);
            });

            modelBuilder.Entity<Game>(entity =>
            {
                entity.HasKey(g => g.GameId);
                entity.Property(g => g.Name).IsRequired().HasMaxLength(100);
                entity.Property(g => g.ShortDescription).HasMaxLength(500);
                entity.Property(g => g.DetailedDescription).HasColumnType("NTEXT");
                entity.Property(g => g.Price).HasColumnType("decimal(18, 2)");
                entity.Property(g => g.Developer).HasMaxLength(200);
                entity.Property(g => g.Publisher).HasMaxLength(200);
                entity.Property(g => g.Categories).HasMaxLength(500);
                entity.Property(g => g.Tags).HasMaxLength(500);
                entity.Property(g => g.HeaderImageUrl).HasMaxLength(500);
                entity.Property(g => g.BackgroundImage).HasMaxLength(500);
                entity.Property(g => g.IsFeatured).HasDefaultValue(false);
                entity.Property(g => g.IsPublished).HasDefaultValue(true);
            });
        }
    }
}
