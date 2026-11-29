using LushThreads.Domain.Entites;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace LushThreads.Infrastructure.Data
{
    public class ApplicationDbContext : IdentityDbContext
    {
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options)
        {
        }
        public DbSet<ApplicationUser> ApplicationUsers { get; set; }
        public DbSet<Product> Products { get; set; }
        public DbSet<Category> Categories { get; set; }
        public DbSet<Brand> Brands { get; set; }
        public DbSet<UserDevice> UserDevices { get; set; }
        public DbSet<SecurityActivity> SecurityActivities { get; set; }

        public DbSet<CartItem> CartItems { get; set; }
        public DbSet<OrderHeader> OrderHeaders { get; set; }
        public DbSet<OrderDetail> OrderDetails { get; set; }
        public DbSet<PaymentMethod> PaymentMethods { get; set; }
        public DbSet<Stock> Stocks { get; set; }
        public DbSet<AdminActivity> AdminActivities { get; set; }
        public DbSet<OtpVerification> OtpVerifications { get; set; }




        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<OtpVerification>(entity =>
            {
                entity.HasKey(o => o.Id);
                entity.Property(o => o.CodeHash).HasMaxLength(128).IsRequired();
                entity.Property(o => o.Target).HasMaxLength(256);
                entity.HasOne(o => o.User)
                    .WithMany()
                    .HasForeignKey(o => o.UserId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasIndex(o => new { o.UserId, o.Purpose, o.ConsumedAt, o.InvalidatedAt });
                entity.HasIndex(o => o.ExpiresAt);
            });
            modelBuilder.Entity<CartItem>(entity =>
            {
                entity.Property(ci => ci.Size).HasMaxLength(32).IsRequired();
                entity.ToTable(t => t.HasCheckConstraint("CK_CartItems_Quantity_Positive", "[Quantity] > 0"));
                entity.HasIndex(ci => new { ci.UserId, ci.ProductId, ci.Size })
                    .IsUnique()
                    .HasDatabaseName("IX_CartItems_UserId_ProductId_Size");
                entity.HasOne(ci => ci.Product)
                    .WithMany()
                    .HasForeignKey(ci => ci.ProductId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(ci => ci.User)
                    .WithMany(u => u.CartItems)
                    .HasForeignKey(ci => ci.UserId);
            });

            modelBuilder.Entity<Product>(entity =>
            {
                entity.Property(p => p.Product_Price).HasPrecision(18, 2);
                entity.HasIndex(p => new { p.IsFeatured, p.DateAdded })
                    .HasDatabaseName("IX_Products_IsFeatured_DateAdded");
            });

            modelBuilder.Entity<Stock>(entity =>
            {
                entity.Property(s => s.Size).HasMaxLength(32).IsRequired();
                entity.ToTable(t => t.HasCheckConstraint("CK_Stocks_Quantity_NonNegative", "[Quantity] >= 0"));
                entity.HasIndex(s => new { s.Product_Id, s.Size })
                    .IsUnique()
                    .HasDatabaseName("IX_Stocks_ProductId_Size");
            });

            modelBuilder.Entity<OrderHeader>(entity =>
            {
                entity.Property(o => o.OrderTotal).HasPrecision(18, 2);
                entity.Property(o => o.Subtotal).HasPrecision(18, 2);
                entity.Property(o => o.ShippingFee).HasPrecision(18, 2);
                entity.Property(o => o.Tax).HasPrecision(18, 2);
                entity.Property(o => o.OrderStatus).HasMaxLength(64);
                entity.Property(o => o.PaymentStatus).HasMaxLength(64);
                entity.Property(o => o.SessionId).HasMaxLength(255);
                entity.Property(o => o.PaymentIntentId).HasMaxLength(255);

                entity.HasOne(o => o.ApplicationUser)
                    .WithMany()
                    .HasForeignKey(o => o.ApplicationUserId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasIndex(o => new { o.ApplicationUserId, o.OrderDate })
                    .HasDatabaseName("IX_OrderHeaders_UserId_OrderDate");
                entity.HasIndex(o => o.OrderStatus)
                    .HasDatabaseName("IX_OrderHeaders_OrderStatus");
                entity.HasIndex(o => o.SessionId)
                    .IsUnique()
                    .HasFilter("[SessionId] IS NOT NULL")
                    .HasDatabaseName("IX_OrderHeaders_SessionId");
                entity.HasIndex(o => o.PaymentIntentId)
                    .HasFilter("[PaymentIntentId] IS NOT NULL")
                    .HasDatabaseName("IX_OrderHeaders_PaymentIntentId");
            });

            modelBuilder.Entity<OrderDetail>(entity =>
            {
                entity.Property(od => od.price).HasPrecision(18, 2);
                entity.Property(od => od.Size).HasMaxLength(32);

                entity.HasOne(od => od.OrderHeader)
                    .WithMany()
                    .HasForeignKey(od => od.OrderHeaderId)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(od => od.Product)
                    .WithMany(p => p.OrderDetails)
                    .HasForeignKey(od => od.ProductId)
                    .OnDelete(DeleteBehavior.Restrict);
            });
            modelBuilder.Entity<Category>().HasData(
            new Category
            {
                Category_Id = 1,
                Category_Name = "T-Shirts",
            },
            new Category 
            {
                Category_Id = 2,
                Category_Name = "Pantalon",
            },
            new Category
            {
                Category_Id = 3,
                Category_Name = "Shorts",
            }
            );
            modelBuilder.Entity<Brand>().HasData(
                new Brand
                {
                    Brand_Id = 1,
                    Brand_Name = "Nike",
                },
                new Brand
                {
                    Brand_Id = 2,
                    Brand_Name = "Adidas",
                },
                new Brand
                {
                    Brand_Id = 3,
                    Brand_Name = "Puma",
                }
                );
            modelBuilder.Entity<Product>().HasData(
                new Product {
                    Product_Id = 1,
                    Product_Name = "T-Shirt Nike",
                    Product_Description= "Black T-Shirt Nike",
                    imgUrl = "Nika.jpg",
                    Product_Color = "Black",
                    Product_Price = 100,
                    Category_Id = 1,
                    brand_Id = 1,
                    DateAdded = new DateTime(2026, 11, 29, 14, 21, 12, 443, DateTimeKind.Local).AddTicks(4648),
                },
                new Product
                {
                    Product_Id = 2,
                    Product_Name = "Pantalon Adidas",
                    Product_Description = "Red Pantalon Adidas",
                    imgUrl = "Adidas.jpg",
                    Product_Color = "Red",
                    Product_Price = 200,
                    Category_Id = 2,
                    brand_Id = 2,
                    DateAdded = new DateTime(2026, 11, 29, 14, 21, 12, 445, DateTimeKind.Local).AddTicks(8040),
                },
                new Product
                {
                    Product_Id = 3,
                    Product_Name = "Shorts Puma",
                    Product_Description = "Yellow Shorts Puma",
                    imgUrl = "Puma.jpg",
                    Product_Color = "Yellow",
                    Product_Price = 150,
                    Category_Id = 3,
                    brand_Id = 3,
                    DateAdded = new DateTime(2026, 11, 29, 14, 21, 12, 445, DateTimeKind.Local).AddTicks(8074),
                }
                );

        }
    }
}
