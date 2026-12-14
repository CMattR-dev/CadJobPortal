using Microsoft.EntityFrameworkCore;

namespace CadJobPortal.Data;


public class EnterpriseDbContext : DbContext
{
    public DbSet<UserAccount> Users { get; set; }
    public DbSet<Role> Roles { get; set; }
    public DbSet<UserRole> UserRoles { get; set; }
    public DbSet<Approver> Approvers { get; set; }

    public EnterpriseDbContext(DbContextOptions<EnterpriseDbContext> options) : base(options) { }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Configure many-to-many relationship for User <-> Roles
        modelBuilder.Entity<UserRole>().HasKey(ur => new { ur.UserId, ur.RoleId });

        modelBuilder.Entity<UserRole>()
            .HasOne(ur => ur.User)
            .WithMany(u => u.UserRoles)
            .HasForeignKey(ur => ur.UserId);

        modelBuilder.Entity<UserRole>()
            .HasOne(ur => ur.Role)
            .WithMany(r => r.UserRoles)
            .HasForeignKey(ur => ur.RoleId);
    }
}

public class UserAccount
{
    public int Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;

    public ICollection<UserRole> UserRoles { get; set; } = new List<UserRole>();
}

public class Role
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty; // e.g., "Admin", "Engineer", "ClientViewer"
    public string Permissions { get; set; } = string.Empty; // Comma-separated or JSON list of action flags

    public ICollection<UserRole> UserRoles { get; set; } = new List<UserRole>();
}

public class UserRole
{
    public int UserId { get; set; }
    public UserAccount User { get; set; } = null!;

    public int RoleId { get; set; }
    public Role Role { get; set; } = null!;
}

/// <summary>
/// A person the department head has designated to approve jobs. They sign in with a
/// personal link instead of a password. Only a SHA-256 hash of the link's token is stored,
/// so the database alone can't be used to approve anything.
/// </summary>
public class Approver
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Contact { get; set; } = string.Empty; // Email or Teams handle, for reference
    public bool IsBackup { get; set; }
    public string TokenHash { get; set; } = string.Empty;
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime? RevokedUtc { get; set; }

    public bool IsActive => RevokedUtc == null;
    public string RoleLabel => IsBackup ? "Backup Approver" : "Approver";
}
