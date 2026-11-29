using LushThreads.Application.Interfaces;
using LushThreads.Application.ServiceInterfaces;
using LushThreads.Application.ViewModels.Common;
using LushThreads.Application.ViewModels.Products;
using LushThreads.Domain.Entites;
using Microsoft.Extensions.Logging;

namespace LushThreads.Application.Services
{
    /// <summary>
    /// Service class responsible for business logic related to Product entities.
    /// Implements <see cref="IProductService"/>.
    /// </summary>
    public class ProductService : IProductService
    {
        #region Fields

        private readonly IProductRepository _productRepository;
        private readonly IBrandRepository _brandRepository;
        private readonly ICategoryRepository _categoryRepository;
        private readonly IStockRepository _stockRepository;
        private readonly IOrderDetailRepository? _orderDetailRepository;
        private readonly IProductImageStorage _imageStorage;
        private readonly IAdminActivityService _adminActivityService;
        private readonly ILogger<ProductService> _logger;

        #endregion

        #region Constructor

        public ProductService(
            IProductRepository productRepository,
            IBrandRepository brandRepository,
            ICategoryRepository categoryRepository,
            IStockRepository stockRepository,
            IProductImageStorage imageStorage,
            IAdminActivityService adminActivityService,
            ILogger<ProductService> logger,
            IOrderDetailRepository? orderDetailRepository = null)
        {
            _productRepository = productRepository;
            _brandRepository = brandRepository;
            _categoryRepository = categoryRepository;
            _stockRepository = stockRepository;
            _imageStorage = imageStorage;
            _orderDetailRepository = orderDetailRepository;
            _adminActivityService = adminActivityService;
            _logger = logger;
        }

        #endregion

        #region Private Methods

        private async Task<List<SelectOptionDto>> BuildCategoryListAsync()
        {
            var categories = await _categoryRepository.GetAllAsync();
            var categoryLookup = categories.ToDictionary(c => c.Category_Id, c => c.Category_Name);

            return categories.Select(i => new SelectOptionDto(
                i.Category_Id.ToString(),
                i.ParentCategoryId == null
                    ? i.Category_Name
                    : $"-- {(categoryLookup.TryGetValue(i.ParentCategoryId.Value, out var parentName) ? parentName : "Unknown")} > {i.Category_Name}"
            )).ToList();
        }

        #endregion

        #region Public Methods

        public async Task<IEnumerable<Product>> GetAllProductsAsync()
        {
            _logger.LogDebug("Retrieving all products with related data.");
            var products = await _productRepository.GetAllAsync(
                includeProperties: "Stocks,Category,Brand",
                orderBy: q => q.OrderByDescending(p => p.Product_Id)
            );
            _logger.LogDebug("Retrieved {Count} products.", products.Count);
            return products;
        }

        public async Task<Product?> GetProductByIdAsync(int id)
        {
            _logger.LogDebug("Retrieving product with ID {ProductId}.", id);
            var product = await _productRepository.GetAsync(
                filter: p => p.Product_Id == id,
                includeProperties: "Stocks,Category,Brand"
            );
            if (product == null)
                _logger.LogWarning("Product with ID {ProductId} not found.", id);
            return product;
        }

        public async Task<ProductViewModel> GetProductViewModelForUpsertAsync(int id)
        {
            _logger.LogDebug("Preparing ProductViewModel for upsert, ID {ProductId}.", id);

            var viewModel = new ProductViewModel();
            var brands = await _brandRepository.GetAllAsync();
            viewModel.BrandList = brands.Select(i => new SelectOptionDto(i.Brand_Id.ToString(), i.Brand_Name)).ToList();
            viewModel.CategoryList = await BuildCategoryListAsync();

            if (id == 0)
            {
                viewModel.Product = new Product();
                viewModel.Stocks = new List<Stock>();
            }
            else
            {
                viewModel.Product = (await GetProductByIdAsync(id))!;
                if (viewModel.Product == null)
                    return null!;
                viewModel.Stocks = viewModel.Product.Stocks?.ToList() ?? new List<Stock>();
            }

            return viewModel;
        }

        public async Task<int> UpsertProductAsync(ProductViewModel viewModel, ImageUploadInput? file, string? croppedImageData, string userId, string? ipAddress)
        {
            string? newlySavedImageUrl = null;
            string? oldImageToDelete = null;

            try
            {
                _logger.LogInformation("Starting upsert of product '{ProductName}' by user {UserId}.", viewModel.Product?.Product_Name, userId);

                bool isNew = viewModel.Product!.Product_Id == 0;

                // Validate category is not a parent category (must be subcategory)
                var selectedCategory = await _categoryRepository.GetAsync(c => c.Category_Id == viewModel.Product.Category_Id);
                if (selectedCategory != null && selectedCategory.ParentCategoryId == null)
                    throw new InvalidOperationException("Products must be assigned to a subcategory, not a parent category.");

                // Validate stocks before saving image or mutating DB
                var normalizedStocks = new List<Stock>();
                if (viewModel.Stocks != null && viewModel.Stocks.Any())
                {
                    var seenSizes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var stock in viewModel.Stocks)
                    {
                        var normalizedSize = stock.Size?.Trim() ?? string.Empty;
                        if (string.IsNullOrWhiteSpace(normalizedSize))
                            throw new InvalidOperationException("Stock size cannot be empty.");
                        if (stock.Quantity < 0)
                            throw new InvalidOperationException($"Stock quantity for size '{normalizedSize}' cannot be negative.");
                        if (!seenSizes.Add(normalizedSize))
                            throw new InvalidOperationException($"Duplicate stock size '{normalizedSize}' for product.");

                        stock.Size = normalizedSize;
                        normalizedStocks.Add(stock);
                    }
                }

                bool hasNewImage = file != null || !string.IsNullOrWhiteSpace(croppedImageData);
                if (isNew && !hasNewImage)
                {
                    _logger.LogWarning("Attempt to create new product without image.");
                    throw new InvalidOperationException("Product image is required.");
                }

                Product? existingProduct = null;
                if (!isNew)
                {
                    existingProduct = await _productRepository.GetAsync(p => p.Product_Id == viewModel.Product.Product_Id);
                    if (existingProduct == null)
                        throw new InvalidOperationException($"Product with id {viewModel.Product.Product_Id} not found.");
                }

                if (hasNewImage)
                {
                    newlySavedImageUrl = await _imageStorage.SaveProductImageAsync(file, croppedImageData);
                }

                if (isNew)
                {
                    viewModel.Product.imgUrl = newlySavedImageUrl!;
                    viewModel.Product.DateAdded = DateTime.Now;
                    await _productRepository.CreateAsync(viewModel.Product);
                    await _adminActivityService.LogActivityAsync(userId, "AddProduct", $"Add Product (Id: {viewModel.Product.Product_Id})", ipAddress);
                    _logger.LogInformation("Product created with ID {ProductId}.", viewModel.Product.Product_Id);
                }
                else
                {
                    if (hasNewImage && !string.IsNullOrWhiteSpace(existingProduct!.imgUrl))
                    {
                        oldImageToDelete = existingProduct.imgUrl;
                    }

                    existingProduct!.Product_Name = viewModel.Product.Product_Name;
                    existingProduct.Product_Description = viewModel.Product.Product_Description;
                    existingProduct.Product_Price = viewModel.Product.Product_Price;
                    existingProduct.Product_Color = viewModel.Product.Product_Color;
                    existingProduct.IsFeatured = viewModel.Product.IsFeatured;
                    existingProduct.Category_Id = viewModel.Product.Category_Id;
                    existingProduct.brand_Id = viewModel.Product.brand_Id;
                    existingProduct.Product_Rating = viewModel.Product.Product_Rating;
                    existingProduct.imgUrl = newlySavedImageUrl ?? existingProduct.imgUrl;

                    await _productRepository.UpdateAsync(existingProduct);
                    await _adminActivityService.LogActivityAsync(userId, "UpdateProduct", $"Update Product (Id: {existingProduct.Product_Id})", ipAddress);
                    _logger.LogInformation("Product ID {ProductId} updated.", existingProduct.Product_Id);

                    viewModel.Product = existingProduct;
                }

                foreach (var stock in normalizedStocks)
                {
                    stock.Product_Id = viewModel.Product.Product_Id;
                }

                // Diff stocks by size to avoid deleting/recreating existing rows during concurrent checkouts
                var existingStocks = isNew
                    ? new List<Stock>()
                    : await _stockRepository.GetAllAsync(s => s.Product_Id == viewModel.Product.Product_Id);

                var existingBySize = existingStocks.ToDictionary(s => s.Size, StringComparer.OrdinalIgnoreCase);
                var incomingSizes = new HashSet<string>(normalizedStocks.Select(s => s.Size), StringComparer.OrdinalIgnoreCase);

                var removedStocks = existingStocks.Where(s => !incomingSizes.Contains(s.Size)).ToList();
                if (removedStocks.Any())
                    await _stockRepository.DeleteRangeAsync(removedStocks);

                foreach (var stock in normalizedStocks)
                {
                    if (existingBySize.TryGetValue(stock.Size, out var existingStock))
                    {
                        if (existingStock.Quantity != stock.Quantity)
                        {
                            existingStock.Quantity = stock.Quantity;
                            await _stockRepository.UpdateAsync(existingStock);
                        }
                    }
                    else
                    {
                        await _stockRepository.CreateAsync(stock);
                    }
                }

                // Delete replaced image ONLY after DB operations succeed
                if (!string.IsNullOrWhiteSpace(oldImageToDelete))
                {
                    _imageStorage.TryDeleteProductImage(oldImageToDelete);
                }

                return viewModel.Product.Product_Id;
            }
            catch (Exception ex)
            {
                // Prevent orphaned newly-uploaded files when DB operations fail
                if (!string.IsNullOrWhiteSpace(newlySavedImageUrl))
                {
                    _imageStorage.TryDeleteProductImage(newlySavedImageUrl);
                }

                _logger.LogError(ex, "Error during product upsert.");
                throw;
            }
        }

        public async Task DeleteProductAsync(int id, string userId, string? ipAddress)
        {
            try
            {
                _logger.LogInformation("Starting deletion of product ID {ProductId} by user {UserId}.", id, userId);

                var product = await _productRepository.GetAsync(p => p.Product_Id == id, includeProperties: "Stocks");
                if (product == null)
                {
                    _logger.LogWarning("Product with ID {ProductId} not found for deletion.", id);
                    throw new InvalidOperationException($"Product with id {id} not found.");
                }

                if (_orderDetailRepository != null && await _orderDetailRepository.AnyAsync(od => od.ProductId == id))
                    throw new InvalidOperationException("Cannot delete product because it is referenced by existing orders.");

                if (product.Stocks != null && product.Stocks.Any())
                    await _stockRepository.DeleteRangeAsync(product.Stocks);

                var imageUrlToDelete = product.imgUrl;
                await _productRepository.DeleteAsync(product);

                // Delete image ONLY after DB deletion succeeds
                if (!string.IsNullOrEmpty(imageUrlToDelete))
                    _imageStorage.TryDeleteProductImage(imageUrlToDelete);

                await _adminActivityService.LogActivityAsync(userId, "DeleteProduct", $"Delete Product (Id: {id})", ipAddress);
                _logger.LogInformation("Product ID {ProductId} deleted successfully.", id);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting product ID {ProductId}.", id);
                throw;
            }
        }

        public async Task<bool> ToggleFeaturedAsync(int id, string userId, string? ipAddress)
        {
            try
            {
                _logger.LogInformation("Toggling featured status for product ID {ProductId}.", id);
                var product = await _productRepository.GetAsync(p => p.Product_Id == id);
                if (product == null)
                {
                    _logger.LogWarning("Product ID {ProductId} not found for toggle.", id);
                    throw new InvalidOperationException($"Product with id {id} not found.");
                }

                product.IsFeatured = !product.IsFeatured;
                await _productRepository.UpdateAsync(product);

                await _adminActivityService.LogActivityAsync(
                    userId,
                    "ToggleFeatured",
                    $"Toggle Featured Status (Id: {id}, New Status: {product.IsFeatured})",
                    ipAddress);

                _logger.LogInformation("Product ID {ProductId} featured status toggled to {IsFeatured}.", id, product.IsFeatured);
                return product.IsFeatured;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error toggling featured status for product ID {ProductId}.", id);
                throw;
            }
        }

        #endregion
    }
}
