// Shared notification, size modal, quick view modal, and HTML sanitization helpers live in ~/js/shared/storefront-modals.js
        // Back to Top Button Functionality
document.addEventListener('DOMContentLoaded', function () {
    const backToTopButton = document.querySelector('.back-to-top');

    // Show/hide button based on scroll position
    window.addEventListener('scroll', function () {
        if (window.scrollY > 300) { // Show button after scrolling 300px
            backToTopButton.classList.add('visible');
        } else {
            backToTopButton.classList.remove('visible');
        }
    });

    // Smooth scroll to top when button is clicked
    backToTopButton.addEventListener('click', function () {
        window.scrollTo({
            top: 0,
            behavior: 'smooth'
        });
    });
});
    // Filter function
    document.addEventListener('DOMContentLoaded', function() {
        document.querySelectorAll('.filter-btn').forEach(button => {
            button.addEventListener('click', function(e) {
                e.preventDefault();
                const categoryId = this.dataset.categoryId || '';
                document.querySelectorAll('.filter-btn').forEach(btn => btn.classList.remove('active'));
                this.classList.add('active');
                loadProducts(categoryId);
            });
        });

        function loadProducts(categoryId) {
            fetch(`/Customer/Home?categoryId=${categoryId}`, {
                headers: {
                    'X-Requested-With': 'XMLHttpRequest'
                }
            })
            .then(response => response.json())
            .then(data => {
                updateProductContainer(data.products);
            })
            .catch(error => {
                console.error('Error fetching products:', error);
                showNotification(false, 'Failed to load products');
            });
        }

        function updateProductContainer(products) {
            const productContainer = document.getElementById('productContainer');
            productContainer.innerHTML = '';

            if (products && products.length > 0) {
                const antiForgeryToken = escapeHtml(document.querySelector('input[name="__RequestVerificationToken"]')?.value || '');
                products.forEach(product => {
                    const productId = Number.parseInt(product.product_Id, 10) || 0;
                    const productName = escapeHtml(product.product_Name || 'Unnamed Product');
                    const brandName = escapeHtml(product.brandName || 'Unknown');
                    const price = product.product_Price ? Number(product.product_Price).toFixed(2) : '0.00';
                    const rating = Math.max(0, Math.min(5, Number.parseInt(product.product_Rating, 10) || 0));
                    const imgUrl = safeImageUrl(product.imgUrl);
                    const isFeatured = Boolean(product.isFeatured);

                    const productHtml = `
                        <div class="pro group cursor-pointer relative">
                            <div class="relative overflow-hidden rounded-2xl">
                                <img src="${imgUrl}" alt="${productName}" class="product-img w-full h-auto object-cover transition-transform duration-700 group-hover:scale-110" onerror="this.onerror=null;this.src='/img/placeholder.svg';">
                                ${isFeatured ? `
                                    <span class="absolute top-2 left-2 bg-[#088178] text-white text-xs font-bold px-2 py-1 rounded-full shadow-sm">
                                        FEATURED
                                    </span>
                                ` : ''}
                                <div class="icon-overlay">
                                    <button onclick="event.stopPropagation(); showQuickViewModal(${productId});">
                                        <i class="fas fa-eye"></i>
                                    </button>
                                </div>
                            </div>
                            <div class="des p-4">
                                <span class="product-brand">${brandName}</span>
                                <h5 class="product-description">${productName}</h5>
                                <div class="star">
                                    ${Array(rating).fill('<i class="fas fa-star"></i>').join('')}
                                    ${Array(5 - rating).fill('<i class="far fa-star"></i>').join('')}
                                </div>
                                <h4 class="product-price">$${price}</h4>
                            </div>
                            <div class="pro-cart-button absolute bottom-4 right-4" onclick="event.stopPropagation(); showSizeModal(${productId})">
                                <i class="fas fa-shopping-cart text-[#088178]"></i>
                            </div>
                            <form class="add-to-cart-form" data-product-id="${productId}" style="display: none;">
                                <input type="hidden" name="__RequestVerificationToken" value="${antiForgeryToken}" />
                                <input type="hidden" name="productId" value="${productId}" />
                                <input type="hidden" name="quantity" id="quantity-${productId}" value="1" />
                                <input type="hidden" name="size" id="size-${productId}" value="" />
                            </form>
                        </div>
                    `;
                    productContainer.insertAdjacentHTML('beforeend', productHtml);
                });
            } else {
                productContainer.innerHTML = `
                    <div class="w-full flex flex-col items-center justify-center py-12 px-4">
                        <div class="text-center max-w-md mx-auto">
                            <div class="mb-6">
                                <i class="fas fa-star text-gray-300 text-5xl animate-pulse"></i>
                            </div>
                            <h3 class="text-2xl font-semibold text-gray-800 mb-3">No Products Found</h3>
                            <p class="text-gray-600 mb-6 leading-relaxed">
                                No products match your selection. Explore our full collection to find your style!
                            </p>
                            <div class="mt-6">
                                <a href="/Customer/Home/Shop"
                                   class="inline-flex items-center px-6 py-3 bg-primary text-white rounded-lg hover:bg-primary-dark transition-all duration-300 transform hover:scale-105 shadow-md">
                                    <i class="fas fa-store mr-3"></i>
                                    <span class="font-medium">Explore All Products</span>
                                </a>
                            </div>
                        </div>
                    </div>
                `;
            }

            // Re-attach cart button event listeners
            document.querySelectorAll('.pro-cart-button').forEach(button => {
                button.addEventListener('click', function(e) {
                    e.stopPropagation();
                    const productId = this.getAttribute('onclick').match(/\d+/)[0];
                    showSizeModal(productId);
                });
            });

            // Re-attach product click event listeners
            document.querySelectorAll('.pro').forEach(pro => {
                pro.addEventListener('click', (e) => {
                    if (!e.target.closest('.pro-cart-button') && !e.target.closest('.icon-overlay')) {
                        const productId = pro.querySelector('.add-to-cart-form').dataset.productId;
                        window.location.href = `/Customer/Home/Details/${productId}`;
                    }
                });
            });
        }
    });
        // New Arrivals Slider
        document.addEventListener('DOMContentLoaded', function() {
            const productsContainer = document.getElementById('productsContainer');
            const prevButton = document.getElementById('prevProduct');
            const nextButton = document.getElementById('nextProduct');
            let products;

            try {
                products = JSON.parse(productsContainer.dataset.products || '[]');
            } catch (e) {
                console.error('JSON Parse Error:', e);
                productsContainer.innerHTML = '<p class="text-center text-gray-500">Error loading products.</p>';
                products = [];
                return;
            }

            let currentStartIndex = 0;
            let interval;
            let isTransitioning = false;
            let isDragging = false;
            let startX = 0;
            let currentTranslate = 0;
            let prevTranslate = 0;

            productsContainer.style.willChange = 'transform';
            productsContainer.style.backfaceVisibility = 'hidden';
            productsContainer.style.transition = 'transform 0.8s ease-in-out';

            function getCardWidth() {
                const screenWidth = window.innerWidth;
                if (screenWidth <= 480) return Math.min(document.querySelector('#productsWrapper').offsetWidth - 16, 250 + 8);
                if (screenWidth <= 768) return 180 + 16;
                if (screenWidth <= 1280) return 220 + 16;
                return 250 + 16;
            }

            function createProductCard(product) {
                const card = document.createElement('div');
                card.className = 'pro group cursor-pointer relative';
                const cardWidth = getCardWidth() - 16;
                card.style.width = `${cardWidth}px`;

                const productId = Number.parseInt(product.product_Id, 10) || 0;
                const productName = escapeHtml(product.product_Name || 'Unnamed Product');
                const brandName = escapeHtml(product.brandName || 'Unknown Brand');
                const price = product.product_Price ? Number(product.product_Price).toFixed(2) : '0.00';
                const rating = Math.max(0, Math.min(5, Number.parseInt(product.product_Rating, 10) || 0));
                const imgUrl = safeImageUrl(product.imgUrl);
                const antiForgeryToken = escapeHtml(document.querySelector('input[name="__RequestVerificationToken"]')?.value || '');

                card.innerHTML = `
                    <div class="relative overflow-hidden rounded-2xl">
                        <img src="${imgUrl}" alt="${productName}" class="product-img w-full h-auto object-cover transition-transform duration-700 group-hover:scale-110" onerror="this.onerror=null;this.src='/img/placeholder.svg';">
                        <span class="absolute top-2 left-2 bg-[#FF6B6B] text-white text-xs font-bold px-2 py-1 rounded-full shadow-sm">NEW</span>
                        <div class="icon-overlay">
                            <button onclick="event.stopPropagation(); showQuickViewModal(${productId});">
                                <i class="fas fa-eye"></i>
                            </button>
                        </div>
                    </div>
                    <div class="des p-3">
                        <span class="product-brand text-sm">${brandName}</span>
                        <h5 class="product-description text-base font-medium">${productName}</h5>
                        <div class="star flex items-center">
                            ${'<i class="fas fa-star text-yellow-400 text-xs"></i>'.repeat(rating)}
                            ${'<i class="far fa-star text-yellow-400 text-xs"></i>'.repeat(5 - rating)}
                        </div>
                        <h4 class="product-price text-lg font-semibold">$${price}</h4>
                    </div>
                    <div class="pro-cart-button absolute bottom-3 right-3" onclick="event.stopPropagation(); showSizeModal(${productId})">
                        <i class="fas fa-shopping-cart text-[#088178]"></i>
                    </div>
                    <form class="add-to-cart-form" data-product-id="${productId}" style="display: none;">
                        <input type="hidden" name="__RequestVerificationToken" value="${antiForgeryToken}" />
                        <input type="hidden" name="productId" value="${productId}" />
                        <input type="hidden" name="quantity" id="quantity-${productId}" value="1" />
                        <input type="hidden" name="size" id="size-${productId}" value="" />
                    </form>
                `;
                card.addEventListener('click', (e) => {
                    if (!e.target.closest('.pro-cart-button') && !e.target.closest('.icon-overlay')) {
                        window.location.href = `/Customer/Home/Details/${productId}`;
                    }
                });
                return card;
            }

            productsContainer.innerHTML = '';
            if (products.length) {
                for (let i = 0; i < products.length * 3; i++) {
                    const idx = i % products.length;
                    const card = createProductCard(products[idx]);
                    productsContainer.appendChild(card);
                }
            } else {
                productsContainer.innerHTML = '<p class="text-center text-gray-500">No new arrivals available.</p>';
            }

            const cardWidth = getCardWidth();
            currentTranslate = -cardWidth * products.length;
            prevTranslate = currentTranslate;
            if (products.length) {
                productsContainer.style.transform = `translate3d(${currentTranslate}px, 0, 0)`;
            }

            function updateSliderPosition(direction = 'next') {
                if (isTransitioning || !products.length) return;
                isTransitioning = true;
                const cardWidth = getCardWidth();
                if (direction === 'next') {
                    currentStartIndex = (currentStartIndex + 1) % products.length;
                    currentTranslate -= cardWidth;
                } else {
                    currentStartIndex = (currentStartIndex - 1 + products.length) % products.length;
                    currentTranslate += cardWidth;
                }
                productsContainer.style.transform = `translate3d(${currentTranslate}px, 0, 0)`;
                setTimeout(() => {
                    const limit = cardWidth * products.length * 2;
                    if (Math.abs(currentTranslate) >= limit || currentTranslate >= 0) {
                        currentTranslate = -cardWidth * products.length;
                        productsContainer.style.transition = 'none';
                        productsContainer.style.transform = `translate3d(${currentTranslate}px, 0, 0)`;
                        setTimeout(() => {
                            productsContainer.style.transition = 'transform 0.8s ease-in-out';
                        }, 50);
                    }
                    isTransitioning = false;
                }, 800);
            }

            function cycleCards(direction = 'next') {
                updateSliderPosition(direction);
            }

            if (products.length) {
                interval = setInterval(() => cycleCards('next'), 3500);
            }

            nextButton.addEventListener('click', () => {
                if (isTransitioning || !products.length) return;
                clearInterval(interval);
                cycleCards('next');
                interval = setInterval(() => cycleCards('next'), 3500);
            });

            prevButton.addEventListener('click', () => {
                if (isTransitioning || !products.length) return;
                clearInterval(interval);
                cycleCards('prev');
                interval = setInterval(() => cycleCards('next'), 3500);
            });

            productsContainer.addEventListener('mouseenter', () => clearInterval(interval));
            productsContainer.addEventListener('mouseleave', () => {
                if (!isDragging && products.length) {
                    interval = setInterval(() => cycleCards('next'), 3500);
                }
            });

            let animationFrameId;
            function startDrag(e) {
                if (!products.length) return;
                isDragging = true;
                startX = (e.type === 'touchstart' ? e.touches[0].pageX : e.pageX) - currentTranslate;
                productsContainer.style.cursor = 'grabbing';
                clearInterval(interval);
                cancelAnimationFrame(animationFrameId);
            }

            function moveDrag(e) {
                if (!isDragging) return;
                e.preventDefault();
                cancelAnimationFrame(animationFrameId);
                animationFrameId = requestAnimationFrame(() => {
                    const x = (e.type === 'touchmove' ? e.touches[0].pageX : e.pageX) - startX;
                    currentTranslate = x;
                    productsContainer.style.transition = 'none';
                    productsContainer.style.transform = `translate3d(${currentTranslate}px, 0, 0)`;
                });
            }

            function endDrag() {
                if (!isDragging) return;
                isDragging = false;
                productsContainer.style.cursor = 'pointer';
                productsContainer.style.transition = 'transform 0.5s ease-in-out';
                const cardWidth = getCardWidth();
                const threshold = cardWidth / 2;
                const draggedDistance = currentTranslate - prevTranslate;
                if (Math.abs(draggedDistance) > threshold) {
                    cycleCards(draggedDistance < 0 ? 'next' : 'prev');
                } else {
                    productsContainer.style.transform = `translate3d(${prevTranslate}px, 0, 0)`;
                    isTransitioning = false;
                }
                prevTranslate = currentTranslate;
                if (products.length) {
                    interval = setInterval(() => cycleCards('next'), 3500);
                }
            }

            productsContainer.addEventListener('mousedown', startDrag);
            productsContainer.addEventListener('mousemove', moveDrag);
            productsContainer.addEventListener('mouseup', endDrag);
            productsContainer.addEventListener('mouseleave', endDrag);
            productsContainer.addEventListener('touchstart', startDrag);
            productsContainer.addEventListener('touchmove', moveDrag);
            productsContainer.addEventListener('touchend', endDrag);
            productsContainer.addEventListener('selectstart', (e) => e.preventDefault());

            window.addEventListener('resize', () => {
                if (!products.length) return;
                const cardWidth = getCardWidth();
                currentTranslate = -cardWidth * products.length;
                prevTranslate = currentTranslate;
                productsContainer.style.transition = 'none';
                productsContainer.style.transform = `translate3d(${currentTranslate}px, 0, 0)`;
                Array.from(productsContainer.children).forEach(card => {
                    card.style.width = `${cardWidth - 16}px`;
                });
                setTimeout(() => {
                    productsContainer.style.transition = 'transform 0.8s ease-in-out';
                }, 50);
            });

            // Initialize cart button event listeners
            document.querySelectorAll('.pro-cart-button').forEach(button => {
                button.addEventListener('click', function(e) {
                    e.stopPropagation();
                    const productId = this.getAttribute('onclick').match(/\d+/)[0];
                    showSizeModal(productId);
                });
            });

            // Show initial notifications
            if (window.LushThreadsPageConfig) {
                if (window.LushThreadsPageConfig.showSuccessMessage) {
                    showNotification(true, "Item added to cart successfully!");
                }
                if (window.LushThreadsPageConfig.showErrorMessage && window.LushThreadsPageConfig.errorMessage) {
                    showNotification(false, window.LushThreadsPageConfig.errorMessage);
                }
            }
        });
 // Popular Brands Slider
        document.addEventListener('DOMContentLoaded', function () {
            const brandsContainer = document.getElementById('brandsContainer');
            const prevButton = document.getElementById('prevBrand');
            const nextButton = document.getElementById('nextBrand');
            let brands;

            console.log('Raw data-brands:', brandsContainer.dataset.brands);
            try {
                brands = JSON.parse(brandsContainer.dataset.brands || '[]');
                console.log('Parsed brands:', brands);
                console.log('Unique brands:', [...new Set(brands.map(b => b.Name))]);
            } catch (e) {
                console.error('JSON Parse Error:', e, 'Raw Data:', brandsContainer.dataset.brands);
                brands = [
                    { Name: "Nike", ImgUrl: "/img/brands/nike.webp", Link: "/Customer/Home/ShopByBrand?brand=nike" },
                    { Name: "Adidas", ImgUrl: "/img/brands/adidas.jpeg", Link: "/Customer/Home/ShopByBrand?brand=adidas" },
                    { Name: "Puma", ImgUrl: "/img/brands/puma.jpg", Link: "/Customer/Home/ShopByBrand?brand=puma" },
                    { Name: "Zara", ImgUrl: "/img/brands/zara.jpeg", Link: "/Customer/Home/ShopByBrand?brand=zara" },
                    { Name: "H&M", ImgUrl: "/img/brands/hm.jpg", Link: "/Customer/Home/ShopByBrand?brand=hm" },
                    { Name: "Levi's", ImgUrl: "/img/brands/levis.jpg", Link: "/Customer/Home/ShopByBrand?brand=levis" },
                    { Name: "NightBird", ImgUrl: "/img/brands/nightbird.jpg", Link: "/Customer/Home/ShopByBrand?brand=nightbird" },
                    { Name: "Local Brands", ImgUrl: "/img/brands/local.webp", Link: "/Customer/Home/ShopByBrand?brand=local" }
                ];
                console.log('Using hardcoded brands:', brands);
            }

            if (!brands.length) {
                console.warn('No brands data available.');
                brandsContainer.innerHTML = '<p class="text-center text-gray-500">No brands available.</p>';
                return;
            }

            let currentStartIndex = 0;
            let interval;
            let isTransitioning = false;
            let isDragging = false;
            let startX = 0;
            let currentTranslate = 0;
            let prevTranslate = 0;

            function isMobileView() {
                return window.innerWidth <= 768;
            }

            function getCardWidth() {
                const screenWidth = window.innerWidth;
                if (screenWidth <= 480) return isMobileView() ? 'calc(50% - 0.5rem)' : Math.min(document.querySelector('#brandsWrapper').offsetWidth - 16, 300 + 8);
                if (screenWidth <= 768) return isMobileView() ? 'calc(50% - 0.5rem)' : 140 + 16;
                if (screenWidth <= 1280) return 180 + 16;
                return 200 + 16;
            }

            function getVisibleCards() {
                const screenWidth = window.innerWidth;
                if (screenWidth <= 480) return isMobileView() ? brands.length : 1;
                if (screenWidth <= 768) return isMobileView() ? brands.length : 3.5;
                if (screenWidth <= 1280) return 5;
                return 6;
            }

            function createBrandCard(brand, isMobile = false) {
                console.log('Creating card for brand:', brand.Name, 'with link:', brand.Link);
                const card = document.createElement('div');
                card.className = 'category-card group cursor-pointer';
                card.style.willChange = isMobile ? 'auto' : 'transform';
                card.style.backfaceVisibility = isMobile ? 'visible' : 'hidden';
                if (!isMobile) {
                    card.style.width = (getCardWidth() - 16) + 'px';
                }
                card.innerHTML = `
                    <a href="${brand.Link || '#'}" class="absolute inset-0 z-10"></a>
                    <div class="relative overflow-hidden rounded-2xl">
                        <img src="${brand.ImgUrl || '/img/placeholder.svg'}" loading="lazy" alt="${brand.Name || 'Brand'}" class="w-full h-auto object-cover transition-transform duration-700 group-hover:scale-110" onerror="this.onerror=null;this.src='/img/placeholder.svg';">
                    </div>
                    <h4 class="category-name">${brand.Name || 'Unknown Brand'}</h4>
                `;
                return card;
            }

            function initializeBrands() {
                const isMobile = isMobileView();
                brandsContainer.innerHTML = '';
                brandsContainer.style.transform = 'none';
                brandsContainer.style.transition = 'none';
                clearInterval(interval);

                if (brands.length) {
                    const uniqueBrands = [...new Map(brands.map(b => [b.Name, b])).values()];
                    if (isMobile) {
                        // Grid layout: show all brands
                        uniqueBrands.forEach(brand => {
                            const card = createBrandCard(brand, true);
                            brandsContainer.appendChild(card);
                        });
                    } else {
                        // Slider layout: triplicate for infinite scroll
                        for (let i = 0; i < uniqueBrands.length * 3; i++) {
                            const idx = i % uniqueBrands.length;
                            const card = createBrandCard(uniqueBrands[idx]);
                            brandsContainer.appendChild(card);
                        }
                        const cardWidth = getCardWidth();
                        currentTranslate = -cardWidth * uniqueBrands.length;
                        prevTranslate = currentTranslate;
                        brandsContainer.style.transform = `translate3d(${currentTranslate}px, 0, 0)`;
                        brandsContainer.style.transition = 'transform 0.8s ease-in-out';
                        startAutoSlide();
                    }
                } else {
                    brandsContainer.innerHTML = '<p class="text-center text-gray-500">No brands available.</p>';
                }
            }

            function updateSliderPosition(direction = 'next') {
                if (isTransitioning || !brands.length || isMobileView()) return;
                isTransitioning = true;
                const cardWidth = getCardWidth();
                if (direction === 'next') {
                    currentStartIndex = (currentStartIndex + 1) % brands.length;
                    currentTranslate -= cardWidth;
                } else {
                    currentStartIndex = (currentStartIndex - 1 + brands.length) % brands.length;
                    currentTranslate += cardWidth;
                }
                brandsContainer.style.transform = `translate3d(${currentTranslate}px, 0, 0)`;
                setTimeout(() => {
                    const limit = cardWidth * brands.length * 2;
                    if (Math.abs(currentTranslate) >= limit || currentTranslate >= 0) {
                        currentTranslate = -cardWidth * brands.length;
                        brandsContainer.style.transition = 'none';
                        brandsContainer.style.transform = `translate3d(${currentTranslate}px, 0, 0)`;
                        setTimeout(() => {
                            brandsContainer.style.transition = 'transform 0.8s ease-in-out';
                        }, 50);
                    }
                    isTransitioning = false;
                }, 800);
            }

            function cycleCards(direction = 'next') {
                updateSliderPosition(direction);
            }

            function startAutoSlide() {
                if (brands.length && !isMobileView()) {
                    clearInterval(interval);
                    interval = setInterval(() => cycleCards('next'), 3500);
                }
            }

            // Initialize brands based on initial viewport
            initializeBrands();

            if (!isMobileView()) {
                nextButton.addEventListener('click', () => {
                    if (isTransitioning || !brands.length) return;
                    clearInterval(interval);
                    cycleCards('next');
                    startAutoSlide();
                });

                prevButton.addEventListener('click', () => {
                    if (isTransitioning || !brands.length) return;
                    clearInterval(interval);
                    cycleCards('prev');
                    startAutoSlide();
                });

                brandsContainer.addEventListener('mouseenter', () => clearInterval(interval));
                brandsContainer.addEventListener('mouseleave', () => {
                    if (!isDragging && brands.length) {
                        startAutoSlide();
                    }
                });

                let animationFrameId;
                function startDrag(e) {
                    if (!brands.length || isMobileView()) return;
                    isDragging = true;
                    startX = (e.type === 'touchstart' ? e.touches[0].pageX : e.pageX) - currentTranslate;
                    brandsContainer.style.cursor = 'grabbing';
                    clearInterval(interval);
                    cancelAnimationFrame(animationFrameId);
                }

                function moveDrag(e) {
                    if (!isDragging || isMobileView()) return;
                    e.preventDefault();
                    cancelAnimationFrame(animationFrameId);
                    animationFrameId = requestAnimationFrame(() => {
                        const x = (e.type === 'touchmove' ? e.touches[0].pageX : e.pageX) - startX;
                        currentTranslate = x;
                        brandsContainer.style.transition = 'none';
                        brandsContainer.style.transform = `translate3d(${currentTranslate}px, 0, 0)`;
                    });
                }

                function endDrag() {
                    if (!isDragging || isMobileView()) return;
                    isDragging = false;
                    brandsContainer.style.cursor = 'pointer';
                    brandsContainer.style.transition = 'transform 0.5s ease-in-out';
                    const cardWidth = getCardWidth();
                    const threshold = cardWidth / 2;
                    const draggedDistance = currentTranslate - prevTranslate;
                    if (Math.abs(draggedDistance) > threshold) {
                        cycleCards(draggedDistance < 0 ? 'next' : 'prev');
                    } else {
                        brandsContainer.style.transform = `translate3d(${prevTranslate}px, 0, 0)`;
                        isTransitioning = false;
                    }
                    prevTranslate = currentTranslate;
                    startAutoSlide();
                }

                brandsContainer.addEventListener('mousedown', startDrag);
                brandsContainer.addEventListener('mousemove', moveDrag);
                brandsContainer.addEventListener('mouseup', endDrag);
                brandsContainer.addEventListener('mouseleave', endDrag);
                brandsContainer.addEventListener('touchstart', startDrag);
                brandsContainer.addEventListener('touchmove', moveDrag);
                brandsContainer.addEventListener('touchend', endDrag);
                brandsContainer.addEventListener('selectstart', (e) => e.preventDefault());
            }

            window.addEventListener('resize', () => {
                if (!brands.length) return;
                initializeBrands();
            });
        });
// Popular Categories Slider
document.addEventListener('DOMContentLoaded', function () {
    const categoriesContainer = document.getElementById('categoriesContainer');
    const prevButton = document.getElementById('prevCategory');
    const nextButton = document.getElementById('nextCategory');
    let categories;

    console.log('Raw data-categories:', categoriesContainer.dataset.categories);
    try {
        categories = JSON.parse(categoriesContainer.dataset.categories || '[]');
        console.log('Parsed categories:', categories);
        console.log('Unique categories:', [...new Set(categories.map(c => c.Name))]);
    } catch (e) {
        console.error('JSON Parse Error:', e, 'Raw Data:', categoriesContainer.dataset.categories);
        categories = [
            { Name: "Bags", ImgUrl: "/img/categories/bags.jpg", Link: "/Customer/Home/ShopByChildCategory?category=bags" },
            { Name: "Jackets", ImgUrl: "/img/categories/jackets.jpg", Link: "/Customer/Home/ShopByChildCategory?category=jackets" },
            { Name: "Hats", ImgUrl: "/img/categories/hats.jpg", Link: "/Customer/Home/ShopByChildCategory?category=hats" },
            { Name: "Shoes", ImgUrl: "/img/categories/shoes.jpg", Link: "/Customer/Home/ShopByChildCategory?category=shoes" },
            { Name: "Pantalons", ImgUrl: "/img/categories/pantalons.jpg", Link: "/Customer/Home/ShopByChildCategory?category=pantalons" },
            { Name: "Dresses", ImgUrl: "/img/categories/dresses.jpg", Link: "/Customer/Home/ShopByChildCategory?category=dresses" },
            { Name: "Shorts", ImgUrl: "/img/categories/shorts.jpg", Link: "/Customer/Home/ShopByChildCategory?category=shorts" },
            { Name: "Hoodie", ImgUrl: "/img/categories/hoodie.jpg", Link: "/Customer/Home/ShopByChildCategory?category=hoodie" }
        ];
        console.log('Using hardcoded categories:', categories);
    }

    if (!categories.length) {
        console.warn('No categories data available.');
        categoriesContainer.innerHTML = '<p class="text-center text-gray-500">No categories available.</p>';
        return;
    }

    let currentStartIndex = 0;
    let interval;
    let isTransitioning = false;
    let isDragging = false;
    let startX = 0;
    let currentTranslate = 0;
    let prevTranslate = 0;
    let uniqueCategoriesLength = 0;

    function isMobileView() {
        return window.innerWidth <= 768;
    }

    function getCardWidth() {
        const screenWidth = window.innerWidth;
        if (screenWidth <= 480) return isMobileView() ? (categoriesContainer.offsetWidth / 2 - 8) : Math.min(document.querySelector('#categoriesWrapper').offsetWidth - 16, 300 + 8);
        if (screenWidth <= 768) return isMobileView() ? (categoriesContainer.offsetWidth / 2 - 8) : 140 + 16;
        if (screenWidth <= 1280) return 180 + 16;
        return 200 + 16;
    }

    function getVisibleCards() {
        const screenWidth = window.innerWidth;
        if (screenWidth <= 480) return isMobileView() ? categories.length : 1;
        if (screenWidth <= 768) return isMobileView() ? categories.length : 3.5;
        if (screenWidth <= 1280) return 5;
        return 6;
    }

    function createCategoryCard(category, isMobile = false) {
        console.log('Creating card for category:', category.Name, 'with link:', category.Link);
        const card = document.createElement('div');
        card.className = 'category-card group cursor-pointer';
        card.style.willChange = isMobile ? 'auto' : 'transform';
        card.style.backfaceVisibility = isMobile ? 'visible' : 'hidden';
        if (!isMobile) {
            card.style.width = (getCardWidth() - 16) + 'px';
            card.style.flexShrink = '0';
        }
        card.innerHTML = `
            <a href="${category.Link || '#'}" class="absolute inset-0 z-10"></a>
            <div class="relative overflow-hidden rounded-2xl">
                <img src="${category.ImgUrl || '/img/placeholder.svg'}" loading="lazy" alt="${category.Name || 'Category'}" class="w-full h-auto object-cover transition-transform duration-700 group-hover:scale-110" onerror="this.onerror=null;this.src='/img/placeholder.svg';">
            </div>
            <h4 class="category-name">${category.Name || 'Unknown Category'}</h4>
        `;
        return card;
    }

    function initializeCategories() {
        const isMobile = isMobileView();
        categoriesContainer.innerHTML = '';
        categoriesContainer.style.transform = 'none';
        categoriesContainer.style.transition = 'none';
        clearInterval(interval);

        if (categories.length) {
            const uniqueCategories = [...new Map(categories.map(c => [c.Name, c])).values()];
            uniqueCategoriesLength = uniqueCategories.length;
            if (isMobile) {
                uniqueCategories.forEach(category => {
                    const card = createCategoryCard(category, true);
                    categoriesContainer.appendChild(card);
                });
            } else {
                for (let i = 0; i < uniqueCategories.length * 3; i++) {
                    const idx = i % uniqueCategories.length;
                    const card = createCategoryCard(uniqueCategories[idx]);
                    categoriesContainer.appendChild(card);
                }
                const cardWidth = getCardWidth();
                currentTranslate = -cardWidth * uniqueCategories.length;
                prevTranslate = currentTranslate;
                categoriesContainer.style.transform = `translate3d(${currentTranslate}px, 0, 0)`;
                categoriesContainer.style.transition = 'transform 0.8s ease-in-out';
                startAutoSlide();
            }
        } else {
            categoriesContainer.innerHTML = '<p class="text-center text-gray-500">No categories available.</p>';
        }
    }

    function updateSliderPosition(direction = 'next') {
        if (isTransitioning || !uniqueCategoriesLength || isMobileView()) return;
        isTransitioning = true;
        const cardWidth = getCardWidth();
        const totalWidth = cardWidth * uniqueCategoriesLength;

        if (direction === 'next') {
            currentStartIndex = (currentStartIndex + 1) % uniqueCategoriesLength;
            currentTranslate -= cardWidth;
        } else {
            currentStartIndex = (currentStartIndex - 1 + uniqueCategoriesLength) % uniqueCategoriesLength;
            currentTranslate += cardWidth;
        }

        categoriesContainer.style.transform = `translate3d(${currentTranslate}px, 0, 0)`;

        setTimeout(() => {
            // Reset translation to maintain infinite scroll
            if (currentTranslate <= -totalWidth * 2 || currentTranslate >= 0) {
                currentTranslate = -totalWidth;
                categoriesContainer.style.transition = 'none';
                categoriesContainer.style.transform = `translate3d(${currentTranslate}px, 0, 0)`;
                setTimeout(() => {
                    categoriesContainer.style.transition = 'transform 0.8s ease-in-out';
                }, 50);
            }
            prevTranslate = currentTranslate;
            isTransitioning = false;
        }, 800);
    }

    function cycleCards(direction = 'next') {
        updateSliderPosition(direction);
    }

    function startAutoSlide() {
        if (uniqueCategoriesLength && !isMobileView()) {
            clearInterval(interval);
            interval = setInterval(() => cycleCards('next'), 3500);
        }
    }

    initializeCategories();

    if (!isMobileView()) {
        nextButton.addEventListener('click', () => {
            if (isTransitioning || !uniqueCategoriesLength) return;
            clearInterval(interval);
            cycleCards('next');
            startAutoSlide();
        });

        prevButton.addEventListener('click', () => {
            if (isTransitioning || !uniqueCategoriesLength) return;
            clearInterval(interval);
            cycleCards('prev');
            startAutoSlide();
        });

        categoriesContainer.addEventListener('mouseenter', () => clearInterval(interval));
        categoriesContainer.addEventListener('mouseleave', () => {
            if (!isDragging && uniqueCategoriesLength) {
                startAutoSlide();
            }
        });

        let animationFrameId;
        function startDrag(e) {
            if (!uniqueCategoriesLength || isMobileView()) return;
            isDragging = true;
            startX = (e.type === 'touchstart' ? e.touches[0].pageX : e.pageX) - currentTranslate;
            categoriesContainer.style.cursor = 'grabbing';
            clearInterval(interval);
            cancelAnimationFrame(animationFrameId);
        }

        function moveDrag(e) {
            if (!isDragging || isMobileView()) return;
            e.preventDefault();
            cancelAnimationFrame(animationFrameId);
            animationFrameId = requestAnimationFrame(() => {
                const x = (e.type === 'touchmove' ? e.touches[0].pageX : e.pageX) - startX;
                currentTranslate = x;
                categoriesContainer.style.transition = 'none';
                categoriesContainer.style.transform = `translate3d(${currentTranslate}px, 0, 0)`;
            });
        }

        function endDrag() {
            if (!isDragging || isMobileView()) return;
            isDragging = false;
            categoriesContainer.style.cursor = 'pointer';
            categoriesContainer.style.transition = 'transform 0.5s ease-in-out';
            const cardWidth = getCardWidth();
            const threshold = cardWidth / 2;
            const draggedDistance = currentTranslate - prevTranslate;
            if (Math.abs(draggedDistance) > threshold) {
                cycleCards(draggedDistance < 0 ? 'next' : 'prev');
            } else {
                categoriesContainer.style.transform = `translate3d(${prevTranslate}px, 0, 0)`;
                isTransitioning = false;
            }
            prevTranslate = currentTranslate;
            startAutoSlide();
        }

        categoriesContainer.addEventListener('mousedown', startDrag);
        categoriesContainer.addEventListener('mousemove', moveDrag);
        categoriesContainer.addEventListener('mouseup', endDrag);
        categoriesContainer.addEventListener('mouseleave', endDrag);
        categoriesContainer.addEventListener('touchstart', startDrag);
        categoriesContainer.addEventListener('touchmove', moveDrag);
        categoriesContainer.addEventListener('touchend', endDrag);
        categoriesContainer.addEventListener('selectstart', (e) => e.preventDefault());
    }

    window.addEventListener('resize', () => {
        if (!categories.length) return;
        initializeCategories();
    });
});
//scroll animates
            document.addEventListener('DOMContentLoaded', () => {
                const animateOnScroll = (entries, observer) => {
                    entries.forEach(entry => {
                        if (entry.isIntersecting) {
                            entry.target.classList.add('visible');
                            observer.unobserve(entry.target);
                        }
                    });
                };

                const observerOptions = {
                    root: null,
                    rootMargin: '0px',
                    threshold: 0.3
                };

                const observer = new IntersectionObserver(animateOnScroll, observerOptions);

                // Observe all animated elements
                document.querySelectorAll('.scroll-animate').forEach(el => observer.observe(el));
            });
