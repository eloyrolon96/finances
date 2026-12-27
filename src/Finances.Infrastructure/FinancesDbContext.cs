using System.Text.Json;
using Finances.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Design;

namespace Finances.Infrastructure;

public sealed class FinancesDbContext(DbContextOptions<FinancesDbContext> options) : DbContext(options)
{
    public const string UniqueEmailIndex = "ix_users_email";

    public DbSet<User> Users => Set<User>();

    public DbSet<Session> Sessions => Set<Session>();

    public DbSet<Account> Accounts => Set<Account>();

    public DbSet<Transaction> Transactions => Set<Transaction>();

    public DbSet<Category> Categories => Set<Category>();

    public DbSet<CategoryRule> CategoryRules => Set<CategoryRule>();

    public DbSet<StatementImport> Imports => Set<StatementImport>();

    public DbSet<Alert> Alerts => Set<Alert>();

    public DbSet<PendingReview> PendingReviews => Set<PendingReview>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>(table =>
        {
            table.ToTable("users");
            table.HasKey(user => user.Id);
            table.Property(user => user.Id).HasColumnName("id").ValueGeneratedNever();
            table.Property(user => user.Email).HasColumnName("email").HasMaxLength(Email.MaxLength)
                .HasConversion(email => email.Value, value => ReadEmail(value));
            table.Property(user => user.PasswordHash).HasColumnName("password_hash");
            table.Property(user => user.CreatedAt).HasColumnName("created_at");
            table.HasIndex(user => user.Email).IsUnique().HasDatabaseName(UniqueEmailIndex);
        });

        modelBuilder.Entity<Session>(table =>
        {
            table.ToTable("sessions");
            table.HasKey(session => session.Id);
            table.Property(session => session.Id).HasColumnName("id").ValueGeneratedNever();
            table.Property(session => session.UserId).HasColumnName("user_id");
            table.Property(session => session.TokenHash).HasColumnName("token_hash");
            table.Property(session => session.StartedAt).HasColumnName("started_at");
            table.Property(session => session.LastUsedAt).HasColumnName("last_used_at");
            table.HasIndex(session => session.TokenHash).IsUnique().HasDatabaseName("ix_sessions_token_hash");
            table.HasIndex(session => session.UserId).HasDatabaseName("ix_sessions_user_id");
            table.HasOne<User>().WithMany().HasForeignKey(session => session.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Account>(table =>
        {
            table.ToTable("accounts");
            table.HasKey(account => account.Id);
            table.Property(account => account.Id).HasColumnName("id").ValueGeneratedNever();
            table.Property(account => account.UserId).HasColumnName("user_id");
            table.Property(account => account.Name).HasColumnName("name").HasMaxLength(Account.MaxNameLength);
            table.Property(account => account.Type).HasColumnName("type");
            table.Property(account => account.Currency).HasColumnName("currency");
            table.Property(account => account.CreatedAt).HasColumnName("created_at");
            table.HasIndex(account => account.UserId).HasDatabaseName("ix_accounts_user_id");
            table.HasOne<User>().WithMany().HasForeignKey(account => account.UserId).OnDelete(DeleteBehavior.NoAction);
        });

        modelBuilder.Entity<Transaction>(table =>
        {
            table.ToTable("transactions");
            table.HasKey(transaction => transaction.Id);
            table.Property(transaction => transaction.Id).HasColumnName("id").ValueGeneratedNever();
            table.Property(transaction => transaction.AccountId).HasColumnName("account_id");
            table.Property(transaction => transaction.Date).HasColumnName("date");
            table.Property(transaction => transaction.Amount).HasColumnName("amount").HasPrecision(14, 2);
            table.Property(transaction => transaction.Currency).HasColumnName("currency");
            table.Property(transaction => transaction.Description).HasColumnName("description")
                .HasMaxLength(Transaction.MaxDescriptionLength);
            table.Property(transaction => transaction.SourceFingerprint).HasColumnName("source_fingerprint");
            table.Property(transaction => transaction.CategoryId).HasColumnName("category_id");
            table.Ignore(transaction => transaction.Money);
            table.HasIndex(transaction => transaction.CategoryId).HasDatabaseName("ix_transactions_category_id");
            table.HasOne<Category>().WithMany().HasForeignKey(transaction => transaction.CategoryId).OnDelete(DeleteBehavior.SetNull);
            table.HasIndex(transaction => new { transaction.AccountId, transaction.Date, transaction.Id })
                .HasDatabaseName("ix_transactions_account_id_date_id");
            // Prevents deleting an account with transactions, even if they are added at the same time.
            table.HasOne<Account>().WithMany().HasForeignKey(transaction => transaction.AccountId).OnDelete(DeleteBehavior.NoAction);
        });

        modelBuilder.Entity<Category>(table =>
        {
            table.ToTable("categories");
            table.HasKey(category => category.Id);
            table.Property(category => category.Id).HasColumnName("id").ValueGeneratedNever();
            table.Property(category => category.UserId).HasColumnName("user_id");
            table.Property(category => category.Name).HasColumnName("name").HasMaxLength(Category.MaxNameLength);
            table.Property(category => category.NameKey).HasColumnName("name_key").HasMaxLength(Category.MaxNameLength);
            table.Property(category => category.ExcludedFromReports).HasColumnName("excluded_from_reports");
            table.HasIndex(category => new { category.UserId, category.NameKey })
                .IsUnique().HasDatabaseName("ix_categories_user_id_name_key");
            table.HasOne<User>().WithMany().HasForeignKey(category => category.UserId).OnDelete(DeleteBehavior.NoAction);
        });

        modelBuilder.Entity<CategoryRule>(table =>
        {
            table.ToTable("category_rules");
            table.HasKey(rule => rule.Id);
            table.Property(rule => rule.Id).HasColumnName("id").ValueGeneratedNever();
            table.Property(rule => rule.UserId).HasColumnName("user_id");
            table.Property(rule => rule.CategoryId).HasColumnName("category_id");
            table.Property(rule => rule.Text).HasColumnName("text").HasMaxLength(CategoryRule.MaxTextLength);
            table.Property(rule => rule.TextKey).HasColumnName("text_key").HasMaxLength(CategoryRule.MaxTextLength);
            table.HasIndex(rule => new { rule.UserId, rule.TextKey })
                .IsUnique().HasDatabaseName("ix_category_rules_user_id_text_key");
            table.HasIndex(rule => rule.CategoryId).HasDatabaseName("ix_category_rules_category_id");
            table.HasOne<User>().WithMany().HasForeignKey(rule => rule.UserId).OnDelete(DeleteBehavior.NoAction);
            table.HasOne<Category>().WithMany().HasForeignKey(rule => rule.CategoryId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<StatementImport>(table =>
        {
            table.ToTable("imports");
            table.HasKey(import => import.Id);
            table.Property(import => import.Id).HasColumnName("id").ValueGeneratedNever();
            table.Property(import => import.AccountId).HasColumnName("account_id");
            table.Property(import => import.UploadedAt).HasColumnName("uploaded_at");
            table.Property(import => import.Options).HasColumnName("options").HasColumnType("jsonb")
                .HasConversion(
                    options => JsonSerializer.Serialize(options, JsonSerializerOptions.Default),
                    json => JsonSerializer.Deserialize<ReadingOptions>(json, JsonSerializerOptions.Default)!);
            table.Property(import => import.Content).HasColumnName("content");
            table.Property(import => import.Status).HasColumnName("status");
            table.Property(import => import.RowsRead).HasColumnName("rows_read");
            table.Property(import => import.Added).HasColumnName("added");
            table.Property(import => import.Reason).HasColumnName("reason");
            table.Property(import => import.TotalErrors).HasColumnName("total_errors");
            // The list is replaced as a whole and never modified: comparing the reference is enough.
            table.Property(import => import.Errors).HasColumnName("errors").HasColumnType("jsonb")
                .HasConversion(
                    errors => JsonSerializer.Serialize(errors, JsonSerializerOptions.Default),
                    json => JsonSerializer.Deserialize<List<RowError>>(json, JsonSerializerOptions.Default)!,
                    new ValueComparer<IReadOnlyList<RowError>>(
                        (left, right) => ReferenceEquals(left, right), errors => errors.Count, errors => errors));
            table.HasIndex(import => new { import.AccountId, import.UploadedAt })
                .HasDatabaseName("ix_imports_account_id_uploaded_at");
            table.HasIndex(import => import.UploadedAt)
                .HasFilter($"status = '{StatementImport.Pending}'").HasDatabaseName("ix_imports_pending");
            table.HasOne<Account>().WithMany().HasForeignKey(import => import.AccountId).OnDelete(DeleteBehavior.NoAction);
        });

        modelBuilder.Entity<Alert>(table =>
        {
            table.ToTable("alerts");
            table.HasKey(alert => alert.Id);
            table.Property(alert => alert.Id).HasColumnName("id").ValueGeneratedNever();
            // Without a foreign key: checking it would make reviews and imports of the same account wait for each other.
            table.Property(alert => alert.AccountId).HasColumnName("account_id");
            table.Property(alert => alert.Type).HasColumnName("type");
            table.Property(alert => alert.ChargeId).HasColumnName("charge_id");
            table.Property(alert => alert.PreviousId).HasColumnName("previous_id");
            table.Property(alert => alert.EarlierId).HasColumnName("earlier_id");
            table.Property(alert => alert.Dismissed).HasColumnName("dismissed");
            table.Ignore(alert => alert.Anomaly);
            table.HasIndex(alert => new { alert.ChargeId, alert.PreviousId, alert.EarlierId, alert.Type })
                .IsUnique().AreNullsDistinct(false).HasDatabaseName("ix_alerts_transactions_type");
            table.HasIndex(alert => alert.AccountId).HasDatabaseName("ix_alerts_account_id");
            table.HasIndex(alert => alert.PreviousId).HasDatabaseName("ix_alerts_previous_id");
            table.HasIndex(alert => alert.EarlierId).HasDatabaseName("ix_alerts_earlier_id");
            // Deleting a transaction deletes its alerts.
            table.HasOne<Transaction>().WithMany().HasForeignKey(alert => alert.ChargeId).OnDelete(DeleteBehavior.Cascade);
            table.HasOne<Transaction>().WithMany().HasForeignKey(alert => alert.PreviousId).OnDelete(DeleteBehavior.Cascade);
            table.HasOne<Transaction>().WithMany().HasForeignKey(alert => alert.EarlierId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PendingReview>(table =>
        {
            table.ToTable("pending_reviews");
            table.HasKey(review => review.Id);
            table.Property(review => review.Id).HasColumnName("id").UseIdentityAlwaysColumn();
            // Without a foreign key, for the same reason. Reviewing an account that no longer exists does nothing.
            table.Property(review => review.AccountId).HasColumnName("account_id");
            table.Property(review => review.RetryAt).HasColumnName("retry_at");
            table.HasIndex(review => review.AccountId).HasDatabaseName("ix_pending_reviews_account_id");
        });

        modelBuilder.Entity<LoginAttempts>(table =>
        {
            table.ToTable("login_attempts");
            table.HasKey(attempts => attempts.EmailHash);
            table.Property(attempts => attempts.EmailHash).HasColumnName("email_hash");
            table.Property(attempts => attempts.Failures).HasColumnName("failures");
            table.Property(attempts => attempts.BlockedUntil).HasColumnName("blocked_until");
        });
    }

    private static Email ReadEmail(string value) =>
        Email.TryCreate(value, out var email) ? email : throw new InvalidOperationException("The database contains an invalid email.");
}

/// <summary>Lets <c>dotnet ef</c> generate migrations without a database or configuration.</summary>
internal sealed class FinancesDbContextFactory : IDesignTimeDbContextFactory<FinancesDbContext>
{
    public FinancesDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<FinancesDbContext>().UseNpgsql().Options);
}
