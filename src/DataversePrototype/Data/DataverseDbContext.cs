using Microsoft.EntityFrameworkCore;

namespace DataversePrototype.Data;

public sealed class DataverseDbContext(DbContextOptions<DataverseDbContext> options) : DbContext(options)
{
    public DbSet<MntUser> Users => Set<MntUser>();

    public DbSet<MntTicket> Tickets => Set<MntTicket>();

    public DbSet<MntTicketHistory> Histories => Set<MntTicketHistory>();

    public DbSet<MntApproval> Approvals => Set<MntApproval>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // 表名 / 列名统一 mnt_ 前缀，和 Dataverse v2 模型文档保持可对照。
        var user = modelBuilder.Entity<MntUser>();
        user.ToTable("mnt_User");
        user.HasKey(u => u.Id);
        user.Property(u => u.Id).HasColumnName("mnt_Id");
        user.Property(u => u.EmployeeNo).HasColumnName("mnt_EmployeeNo").IsRequired().HasMaxLength(50);
        user.Property(u => u.Name).HasColumnName("mnt_Name").IsRequired().HasMaxLength(100);
        user.Property(u => u.Email).HasColumnName("mnt_Email").IsRequired().HasMaxLength(200);
        user.Property(u => u.Role).HasColumnName("mnt_Role").HasConversion<string>().IsRequired().HasMaxLength(20);
        user.Property(u => u.Department).HasColumnName("mnt_Department").IsRequired().HasMaxLength(100);
        user.Property(u => u.PasswordHash).HasColumnName("mnt_PasswordHash").IsRequired().HasMaxLength(200);
        user.HasIndex(u => u.EmployeeNo).IsUnique();

        var ticket = modelBuilder.Entity<MntTicket>();
        ticket.ToTable("mnt_Ticket");
        ticket.HasKey(t => t.Id);
        ticket.Property(t => t.Id).HasColumnName("mnt_Id");
        ticket.Property(t => t.TicketNumber).HasColumnName("mnt_TicketNumber").IsRequired();
        ticket.Property(t => t.Title).HasColumnName("mnt_Title").IsRequired().HasMaxLength(100);
        ticket.Property(t => t.Device).HasColumnName("mnt_Device").IsRequired().HasMaxLength(50);
        ticket.Property(t => t.Department).HasColumnName("mnt_Department").IsRequired().HasMaxLength(100);
        ticket.Property(t => t.Status).HasColumnName("mnt_Status").HasConversion<string>().IsRequired().HasMaxLength(20);
        ticket.Property(t => t.Priority).HasColumnName("mnt_Priority").HasConversion<string>().IsRequired().HasMaxLength(20);
        ticket.Property(t => t.RequesterId).HasColumnName("mnt_RequesterId");
        ticket.Property(t => t.AssigneeId).HasColumnName("mnt_AssigneeId");
        ticket.Property(t => t.CreatedAt).HasColumnName("mnt_CreatedAt");
        ticket.Property(t => t.ClosedAt).HasColumnName("mnt_ClosedAt");
        ticket.Property(t => t.ApprovalRequired).HasColumnName("mnt_ApprovalRequired");
        ticket.Property(t => t.Version).HasColumnName("mnt_Version").IsConcurrencyToken();
        ticket.HasIndex(t => t.TicketNumber).IsUnique();
        ticket.HasIndex(t => t.Status);

        // 两个 User → Ticket 外键：Requester 必填 Restrict；Assignee 可选 Remove Link 近似为 SetNull。
        ticket.HasOne(t => t.Requester)
            .WithMany(u => u.RequestedTickets)
            .HasForeignKey(t => t.RequesterId)
            .OnDelete(DeleteBehavior.Restrict);
        ticket.HasOne(t => t.Assignee)
            .WithMany(u => u.AssignedTickets)
            .HasForeignKey(t => t.AssigneeId)
            .OnDelete(DeleteBehavior.SetNull);

        var history = modelBuilder.Entity<MntTicketHistory>();
        history.ToTable("mnt_TicketHistory");
        history.HasKey(h => h.Id);
        history.Property(h => h.Id).HasColumnName("mnt_Id");
        history.Property(h => h.TicketId).HasColumnName("mnt_TicketId");
        history.Property(h => h.Action).HasColumnName("mnt_Action").HasConversion<string>().IsRequired().HasMaxLength(20);
        history.Property(h => h.ChangedById).HasColumnName("mnt_ChangedById");
        history.Property(h => h.ChangedAt).HasColumnName("mnt_ChangedAt");
        history.Property(h => h.Note).HasColumnName("mnt_Note").IsRequired().HasMaxLength(500);
        history.HasIndex(h => new { h.TicketId, h.ChangedAt });

        // 历史与审批记录保护审计轨迹：Restrict；ChangedBy 为 Remove Link 近似为 SetNull。
        history.HasOne(h => h.Ticket)
            .WithMany(t => t.History)
            .HasForeignKey(h => h.TicketId)
            .OnDelete(DeleteBehavior.Restrict);
        history.HasOne(h => h.ChangedBy)
            .WithMany(u => u.Histories)
            .HasForeignKey(h => h.ChangedById)
            .OnDelete(DeleteBehavior.SetNull);

        var approval = modelBuilder.Entity<MntApproval>();
        approval.ToTable("mnt_Approval");
        approval.HasKey(a => a.Id);
        approval.Property(a => a.Id).HasColumnName("mnt_Id");
        approval.Property(a => a.TicketId).HasColumnName("mnt_TicketId");
        approval.Property(a => a.ApproverId).HasColumnName("mnt_ApproverId");
        approval.Property(a => a.Decision).HasColumnName("mnt_Decision").HasConversion<string>().IsRequired().HasMaxLength(20);
        approval.Property(a => a.Comment).HasColumnName("mnt_Comment").IsRequired().HasMaxLength(500);
        approval.Property(a => a.DecidedAt).HasColumnName("mnt_DecidedAt");
        approval.Property(a => a.CreatedAt).HasColumnName("mnt_CreatedAt");
        approval.HasIndex(a => new { a.TicketId, a.Decision });

        approval.HasOne(a => a.Ticket)
            .WithMany(t => t.Approvals)
            .HasForeignKey(a => a.TicketId)
            .OnDelete(DeleteBehavior.Restrict);
        approval.HasOne(a => a.Approver)
            .WithMany(u => u.Approvals)
            .HasForeignKey(a => a.ApproverId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
