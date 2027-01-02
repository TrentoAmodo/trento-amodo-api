using Microsoft.EntityFrameworkCore;
using TrentoAmodo.Domain.Accounts;
using TrentoAmodo.Domain.Support;

namespace TrentoAmodo.Infrastructure.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<UserSession> Sessions => Set<UserSession>();
    public DbSet<PasswordReset> PasswordResets => Set<PasswordReset>();
    public DbSet<Feedback> Feedback => Set<Feedback>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>(user =>
        {
            user.HasIndex(u => u.Email).IsUnique();
            user.Property(u => u.Email).HasMaxLength(254);
        });
        modelBuilder.Entity<UserSession>(session =>
        {
            session.HasKey(s => s.TokenHash);
            session.HasOne<User>().WithMany().HasForeignKey(s => s.UserId);
        });
        modelBuilder.Entity<PasswordReset>(reset =>
        {
            reset.HasKey(r => r.UserId);
            reset.HasOne<User>().WithOne().HasForeignKey<PasswordReset>(r => r.UserId);
        });
        modelBuilder.Entity<Feedback>(feedback =>
            feedback.Property(f => f.Type).HasConversion<string>().HasMaxLength(32));
    }
}
