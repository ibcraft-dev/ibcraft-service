using Ibcraft.Application.Entity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Ibcraft.DataAccess
{
    public class IbCraftDbContext : IdentityDbContext<UserEntity, IdentityRole<Guid>, Guid>
    {
        public IbCraftDbContext(DbContextOptions<IbCraftDbContext> options)
            : base(options)
        {
            AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);
            AppContext.SetSwitch("Npgsql.DisableDateTimeInfinityConversions", true);
        }

        public DbSet<UserEntity> Users { get; set; }
        public DbSet<QuestionnairePlayerEntity> Questions { get; set; }
        public DbSet<AdminNotificationEntity> AdminNotifications { get; set; }
        public DbSet<SiteSettingsEntity> SiteSettings { get; set; }
        public DbSet<MinecraftPlayerEntity> MinecraftPlayers { get; set; }

        // Settings and authorization must use the same row, even on older installations.
        public IQueryable<SiteSettingsEntity> CurrentSiteSettings =>
            SiteSettings.OrderByDescending(x => x.UpdatedAtUtc).ThenBy(x => x.Id);

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            modelBuilder.Entity<MinecraftPlayerEntity>().HasKey(x => x.Uuid);
            modelBuilder.Entity<MinecraftPlayerEntity>().Property(x => x.Uuid).ValueGeneratedNever();
            modelBuilder.Entity<MinecraftPlayerEntity>().HasIndex(x => x.UserId).IsUnique();
            modelBuilder.Entity<MinecraftPlayerEntity>().HasOne(x => x.User).WithOne()
                .HasForeignKey<MinecraftPlayerEntity>(x => x.UserId).OnDelete(DeleteBehavior.SetNull);
            modelBuilder.Entity<SiteSettingsEntity>().Property(x => x.UseSkinHeads)
                .HasDefaultValue(true).HasSentinel(true);
        }
    }
}
