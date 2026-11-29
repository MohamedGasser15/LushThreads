    const pageSize = (window.LushThreadsShopConfig && window.LushThreadsShopConfig.pageSize) || 18;
    let currentPage = (window.LushThreadsShopConfig && window.LushThreadsShopConfig.currentPage) || 1;
    let totalPages = (window.LushThreadsShopConfig && window.LushThreadsShopConfig.totalPages) || 1;
    let currentCategoryId = (window.LushThreadsShopConfig && window.LushThreadsShopConfig.currentCategoryId) || '';

    // Initialize when DOM is loaded
    document.addEventListener('DOMContentLoaded', function() {
        // Set up filter buttons
        document.querySelectorAll('.filter-btn').forEach(button => {
            button.addEventListener('click', function(e) {
                e.preventDefault();
                currentCategoryId = this.dataset.categoryId || '';
                document.querySelectorAll('.filter-btn').forEach(btn => btn.classList.remove('active'));
                this.classList.add('active');
                loadPage(1);
            });
        });

        // Initialize banner slider
        initializeBannerSlider();
        renderPagination();
        // Attach cart button listeners after initial render
        loadPage(currentPage); // Load initial page to ensure products are rendered
    });

    // Load products for a specific page
    function loadPage(page) {
        const productContainer = document.getElementById('productContainer');
        const loadingSpinner = document.getElementById('loadingSpinner');

        page = Math.max(1, page);
        if (totalPages > 0) {
            page = Math.min(page, totalPages);
        }

        loadingSpinner.classList.add('active');
        productContainer.style.opacity = '0.5';

        let url = `${(window.LushThreadsShopConfig && window.LushThreadsShopConfig.shopUrl) || "/Customer/Home/Shop"}?page=${page}&pageSize=${pageSize}`;
        if (currentCategoryId) {
            url += `&categoryId=${currentCategoryId}`;
        }

        fetch(url, {
            headers: {
                'X-Requested-With': 'XMLHttpRequest'
            }
        })
        .then(response => {
            if (!response.ok) throw new Error('Network response was not ok');
            return response.json();
        })
        .then(data => {
            if (!data.products || !Array.isArray(data.products)) {
                throw new Error('Invalid products data received');
            }

            renderProducts(data.products);
            currentPage = data.currentPage;
            totalPages = data.totalPages;
            renderPagination();
            attachCartButtonListeners(); // Reattach listeners after rendering
        })
        .catch(error => {
            console.error('Error loading page:', error);
            showNotification(false, "Error loading products");
            if (page !== 1) {
                loadPage(1);
            }
        })
        .finally(() => {
            loadingSpinner.classList.remove('active');
            productContainer.style.opacity = '1';
        });
    }

    // Render products in the container
    function renderProducts(products) {
        const productContainer = document.getElementById('productContainer');
        const antiForgeryToken = escapeHtml(document.querySelector('input[name="__RequestVerificationToken"]')?.value || '');

        productContainer.innerHTML = products
            .filter(product => Number.parseInt(product.productId, 10) > 0) // Skip products with missing/invalid productId
            .map(product => {
                const productId = Number.parseInt(product.productId, 10);
                const productName = escapeHtml(product.productName || 'Product');
                const brandName = escapeHtml(product.brandName || '');
                const imgUrl = safeImageUrl(product.imgUrl);
                const rating = Math.max(0, Math.min(5, Number.parseInt(product.productRating, 10) || 0));
                const price = parseFloat(product.productPrice || '0.00').toFixed(2);
                const detailsUrl = escapeHtml((window.LushThreadsShopConfig && window.LushThreadsShopConfig.detailsUrl) || '/Customer/Home/Details');
                return `
                <div class="pro" onclick="window.location.href='${detailsUrl}?id=${productId}'">
                    <img src="${imgUrl}" alt="${productName}" class="product-img" loading="lazy" onerror="this.onerror=null;this.src='/img/placeholder.svg';">
                    ${product.isFeatured ?
                        '<span class="absolute top-2 left-2 bg-[#088178] text-white text-xs font-bold px-2 py-1 rounded-full shadow-sm">FEATURED</span>'
                        : ''}
                    <div class="icon-overlay">
                        <a href="#" onclick="event.stopPropagation(); showQuickViewModal(${productId});" data-tooltip="Quick View"><i class="fas fa-eye"></i></a>
                    </div>
                    <div class="des">
                        <span class="product-brand">${brandName}</span>
                        <h5 class="product-description">${productName}</h5>
                        <div class="star">
                            ${Array(5).fill().map((_, i) =>
                                i < rating ?
                                '<i class="fas fa-star"></i>' :
                                '<i class="far fa-star"></i>'
                            ).join('')}
                        </div>
                        <h4 class="product-price">$${price}</h4>
                    </div>
                    <div class="pro-cart-button" data-product-id="${productId}">
                        <i class="fas fa-shopping-cart"></i>
                    </div>
                    <form class="add-to-cart-form" data-product-id="${productId}" style="display: none;">
                        <input type="hidden" name="__RequestVerificationToken" value="${antiForgeryToken}" />
                        <input type="hidden" name="productId" value="${productId}" />
                        <input type="hidden" name="quantity" id="quantity-${productId}" value="1" />
                        <input type="hidden" name="size" id="size-${productId}" value="" />
                    </form>
                </div>
            `;
            }).join('');
    }

    // Attach event listeners to cart buttons
    function attachCartButtonListeners() {
        document.querySelectorAll('.pro-cart-button').forEach(button => {
            button.removeEventListener('click', handleCartButtonClick);
            button.addEventListener('click', handleCartButtonClick);
        });
    }

    function handleCartButtonClick(e) {
        e.stopPropagation();
        const productId = this.getAttribute('data-product-id');
        if (productId && productId !== '') {
            showSizeModal(productId);
        } else {
            console.warn('Invalid product ID for cart button:', this);
            showNotification(false, "Error: Product ID is invalid");
        }
    }

    // Rest of the script (unchanged functions)
    function renderPagination() {
        const paginationContainer = document.getElementById('pagination');
        paginationContainer.innerHTML = '';

        if (totalPages <= 1) return;

        const prevLink = document.createElement('a');
        prevLink.innerHTML = '<i class="fas fa-long-arrow-alt-left"></i>';
        prevLink.className = currentPage === 1 ? 'disabled' : '';
        prevLink.addEventListener('click', (e) => {
            e.preventDefault();
            if (currentPage > 1) loadPage(currentPage - 1);
        });
        paginationContainer.appendChild(prevLink);

        const startPage = Math.max(1, currentPage - 2);
        const endPage = Math.min(totalPages, currentPage + 2);

        if (startPage > 1) {
            const firstPageLink = document.createElement('a');
            firstPageLink.textContent = '1';
            firstPageLink.className = currentPage === 1 ? 'active' : '';
            firstPageLink.addEventListener('click', (e) => {
                e.preventDefault();
                loadPage(1);
            });
            paginationContainer.appendChild(firstPageLink);

            if (startPage > 2) {
                const ellipsis = document.createElement('span');
                ellipsis.textContent = '...';
                ellipsis.style.padding = '0 10px';
                paginationContainer.appendChild(ellipsis);
            }
        }

        for (let i = startPage; i <= endPage; i++) {
            const pageLink = document.createElement('a');
            pageLink.textContent = i;
            pageLink.className = i === currentPage ? 'active' : '';
            pageLink.addEventListener('click', (e) => {
                e.preventDefault();
                loadPage(i);
            });
            paginationContainer.appendChild(pageLink);
        }

        if (endPage < totalPages) {
            if (endPage < totalPages - 1) {
                const ellipsis = document.createElement('span');
                ellipsis.textContent = '...';
                ellipsis.style.padding = '0 10px';
                paginationContainer.appendChild(ellipsis);
            }

            const lastPageLink = document.createElement('a');
            lastPageLink.textContent = totalPages;
            lastPageLink.className = currentPage === totalPages ? 'active' : '';
            lastPageLink.addEventListener('click', (e) => {
                e.preventDefault();
                loadPage(totalPages);
            });
            paginationContainer.appendChild(lastPageLink);
        }

        const nextLink = document.createElement('a');
        nextLink.innerHTML = '<i class="fas fa-long-arrow-alt-right"></i>';
        nextLink.className = currentPage === totalPages ? 'disabled' : '';
        nextLink.addEventListener('click', (e) => {
            e.preventDefault();
            if (currentPage < totalPages) loadPage(currentPage + 1);
        });
        paginationContainer.appendChild(nextLink);
    }

    function initializeBannerSlider() {
        const banners = document.querySelectorAll('.banner-slide');
        const dots = document.querySelectorAll('.banner-dot');
        let currentIndex = 0;
        let interval;

        function showBanner(index) {
            banners.forEach((banner, i) => {
                banner.style.opacity = i === index ? '1' : '0';
                banner.style.zIndex = i === index ? '1' : '0';
            });

            dots.forEach((dot, i) => {
                dot.classList.toggle('bg-white', i === index);
                dot.classList.toggle('bg-white/50', i !== index);
            });
        }

        function nextBanner() {
            currentIndex = (currentIndex + 1) % banners.length;
            showBanner(currentIndex);
        }

        function startInterval() {
            interval = setInterval(nextBanner, 3000);
        }

        showBanner(0);
        startInterval();

        dots.forEach(dot => {
            dot.addEventListener('click', function() {
                currentIndex = parseInt(this.getAttribute('data-index'));
                showBanner(currentIndex);
                clearInterval(interval);
                startInterval();
            });
        });

        const container = document.getElementById('page-header');
        container.addEventListener('mouseenter', () => clearInterval(interval));
        container.addEventListener('mouseleave', startInterval);
    }

    // Shared notification, size modal, quick view modal, and HTML sanitization helpers live in ~/js/shared/storefront-modals.js
