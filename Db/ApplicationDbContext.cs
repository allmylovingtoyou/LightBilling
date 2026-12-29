using Domain.Client;
using Domain.House;
using Domain.Network;
using Domain.Payment;
using Domain.Tariff;
using Domain.User;
using Microsoft.EntityFrameworkCore;

namespace Db
{
    public class ApplicationDbContext : DbContext
    {
        public ApplicationDbContext()
        {
        }

        public ApplicationDbContext(DbContextOptions options) : base(options)
        {
        }

        public DbSet<SystemUser> SystemUsers { get; set; }
        public DbSet<ClientEvent> ClientEvents { get; set; }
        public DbSet<Client> Clients { get; set; }
        public DbSet<House> Houses { get; set; }
        public DbSet<Tariff> Tariffs { get; set; }

        public DbSet<Subnet> Subnets { get; set; }
        public DbSet<GreyAddress> GreyAddresses { get; set; }
        public DbSet<WhiteAddress> WhiteAddresses { get; set; }
        public DbSet<Payment> Payments { get; set; }

        public DbSet<JoinClientsTariffs> JoinClientsTariffs { get; set; }

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            if (!optionsBuilder.IsConfigured)
            {
                optionsBuilder.UseNpgsql(System.Environment.GetEnvironmentVariable("ConnectionStrings__db") ?? throw new System.InvalidOperationException("Set ConnectionStrings__db"));
            }

            optionsBuilder.UseLazyLoadingProxies();
        }

        // PostgreSQL 9.6 stored wall-clock times. Preserve the clock value of ISO dates
        // sent by the existing client, including dates with a trailing Z.
        protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
        {
            configurationBuilder.Properties<System.DateTime>().HaveConversion<LegacyTimestamp>();
        }

        public sealed class LegacyTimestamp : Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<System.DateTime, System.DateTime>
        {
            public LegacyTimestamp() : base(
                value => System.DateTime.SpecifyKind(value, System.DateTimeKind.Unspecified),
                value => value) { }
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.UseSerialColumns();
            var events = modelBuilder.Entity<ClientEvent>();
            events.HasOne<Client>().WithMany().HasForeignKey(e => e.ClientId).OnDelete(DeleteBehavior.Restrict);
            events.Property(e => e.Kind).HasMaxLength(32).IsRequired();
            events.Property(e => e.Detail).IsRequired();
            events.HasIndex(e => new { e.ClientId, e.Id });
            events.HasIndex(e => e.ResumeAt);
            modelBuilder.Entity<Client>().Property(c => c.CreditValidFrom).HasColumnType("timestamp without time zone");
            modelBuilder.Entity<Client>().Property(c => c.CreditValidTo).HasColumnType("timestamp without time zone");
            modelBuilder.Entity<Payment>().Property(p => p.DateTime).HasColumnType("timestamp without time zone");

            modelBuilder.Entity<GreyAddress>()
                .HasOne(g => g.White)
                .WithOne(w => w.GrayAddress)
                .HasForeignKey<WhiteAddress>(k => k.GrayAddressId);

            // The original schema has two separate foreign keys, not inverse navigations.
            modelBuilder.Entity<GreyAddress>()
                .HasOne(g => g.Client)
                .WithMany()
                .HasForeignKey(g => g.ClientId);

            modelBuilder.Entity<Client>()
                .HasOne(a => a.GreyAddress)
                .WithMany()
                .HasForeignKey(k => k.GreyAddressId);

            modelBuilder.Entity<Client>()
                .HasIndex(i => new {i.GreyAddressId})
                .IsUnique();

            modelBuilder.Entity<JoinClientsTariffs>()
                .HasKey(pt => new {pt.ClientId, pt.TariffId});

            modelBuilder.Entity<JoinClientsTariffs>()
                .HasOne(pt => pt.Client)
                .WithMany(p => p.JoinTariffs)
                .HasForeignKey(pt => pt.ClientId);

            modelBuilder.Entity<JoinClientsTariffs>()
                .HasOne(pt => pt.Tariff)
                .WithMany(p => p.JoinClients)
                .HasForeignKey(pt => pt.TariffId);
        }
    }
}
