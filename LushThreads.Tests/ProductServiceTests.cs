using LushThreads.Application.Interfaces;
using LushThreads.Application.ServiceInterfaces;
using LushThreads.Application.Services;
using LushThreads.Domain.Entites;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging;
using Moq;
using System.Linq.Expressions;

namespace LushThreads.Tests
{
    public class ProductServiceTests
    {
        private readonly Mock<IProductRepository> _productRepoMock = new();
        private readonly Mock<IBrandRepository> _brandRepoMock = new();
        private readonly Mock<ICategoryRepository> _categoryRepoMock = new();
        private readonly Mock<IStockRepository> _stockRepoMock = new();
        private readonly Mock<IProductImageStorage> _imageStorageMock = new();
        private readonly Mock<IAdminActivityService> _activityMock = new();
        private readonly Mock<ILogger<ProductService>> _loggerMock = new();
        private readonly ProductService _sut;

        public ProductServiceTests()
        {
            _sut = new ProductService(
                _productRepoMock.Object,
                _brandRepoMock.Object,
                _categoryRepoMock.Object,
                _stockRepoMock.Object,
                _imageStorageMock.Object,
                _activityMock.Object,
                _loggerMock.Object);
        }

        [Fact]
        public async Task ToggleFeaturedAsync_FlipsIsFeaturedAndUpdates()
        {
            var product = new Product { Product_Id = 3, Product_Name = "Jacket", IsFeatured = false };
            _productRepoMock
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<Product, bool>>>(), null, false, default))
                .ReturnsAsync(product);

            var newStatus = await _sut.ToggleFeaturedAsync(3, "admin-1", "127.0.0.1");

            Assert.True(newStatus);
            Assert.True(product.IsFeatured);
            _productRepoMock.Verify(r => r.UpdateAsync(product, default), Times.Once);
        }

        [Fact]
        public async Task GetProductByIdAsync_ReturnsNull_WhenMissing()
        {
            _productRepoMock
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<Product, bool>>>(), null, false, default))
                .ReturnsAsync((Product)null!);

            var result = await _sut.GetProductByIdAsync(404);

            Assert.Null(result);
        }

        [Fact]
        public async Task UpsertProductAsync_CleansUpNewlyUploadedImage_WhenDatabaseCreateFails()
        {
            _categoryRepoMock.Setup(r => r.GetAsync(It.IsAny<Expression<Func<Category, bool>>>(), null, false, default))
                .ReturnsAsync(new Category { Category_Id = 2, ParentCategoryId = 1 });
            _imageStorageMock.Setup(s => s.SaveProductImageAsync(It.IsAny<ImageUploadInput?>(), null, default))
                .ReturnsAsync(@"\img\products\orphan-test.png");
            _productRepoMock.Setup(r => r.CreateAsync(It.IsAny<Product>(), default))
                .ThrowsAsync(new InvalidOperationException("Simulated DB failure"));

            using var ms = new MemoryStream(new byte[] { 1, 2, 3 });
            var vm = new LushThreads.Application.ViewModels.Products.ProductViewModel
            {
                Product = new Product { Product_Name = "Test", Product_Description = "D", Product_Price = 10m, Product_Color = "Red", Category_Id = 2, brand_Id = 1 }
            };

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                _sut.UpsertProductAsync(vm, new ImageUploadInput(ms, "a.png", 3), null, "admin-1", "127.0.0.1"));

            _imageStorageMock.Verify(s => s.TryDeleteProductImage(@"\img\products\orphan-test.png"), Times.Once);
        }
    }
}
