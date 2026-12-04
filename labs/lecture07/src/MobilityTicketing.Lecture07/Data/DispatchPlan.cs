using Microsoft.EntityFrameworkCore;

namespace MobilityTicketing.Lecture07.Data;

public class DispatchPlan
{
    public string Id { get; set; } = "";
    public DateTime FromUtc { get; set; }
    public DateTime ToUtc { get; set; }
    public DateTime PublishedAtUtc { get; set; }
    public string RowsJson { get; set; } = "[]";
}

public partial class LectureDbContext
{
    public DbSet<DispatchPlan> DispatchPlans => Set<DispatchPlan>();

    partial void ConfigureReadModels(ModelBuilder b)
    {
        b.Entity<DispatchPlan>(entity =>
        {
            entity.ToTable("published_plans", "lab07");
            entity.HasKey(plan => plan.Id);

            entity.Property(plan => plan.Id).HasColumnName("id");
            entity.Property(plan => plan.FromUtc).HasColumnName("from_utc");
            entity.Property(plan => plan.ToUtc).HasColumnName("to_utc");
            entity.Property(plan => plan.PublishedAtUtc)
                .HasColumnName("published_at_utc");

            entity.Property(plan => plan.RowsJson)
                .HasColumnName("rows_json")
                .HasColumnType("jsonb");
        });
    }
}