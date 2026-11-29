(function (window, document) {
    'use strict';

    let currentProductId = null;
    let selectedSize = null;
    let maxQuantity = 10;
    let selectedQuickViewSize = null;

    function getAddToCartUrl() {
        return (window.LushThreadsPageConfig && window.LushThreadsPageConfig.addToCartUrl)
            || (window.LushThreadsShopConfig && window.LushThreadsShopConfig.addToCartUrl)
            || '/Customer/Cart/AddToCart';
    }

    function escapeHtml(value) {
        return String(value ?? '')
            .replace(/&/g, '&amp;')
            .replace(/</g, '&lt;')
            .replace(/>/g, '&gt;')
            .replace(/"/g, '&quot;')
            .replace(/'/g, '&#39;');
    }

    function normalizeSafeImageUrl(url) {
        const raw = String(url ?? '').trim().replace(/\\/g, '/');
        if (!raw) {
            return '/img/placeholder.svg';
        }
        // Reject protocol-relative URLs (//evil.com) and non-HTTP schemes (javascript:, data:, etc.)
        if (raw.startsWith('//')) {
            return '/img/placeholder.svg';
        }
        if (raw.startsWith('/')) {
            return raw;
        }
        if (/^https?:\/\//i.test(raw)) {
            return raw;
        }
        if (/^[a-z][a-z0-9+.-]*:/i.test(raw)) {
            return '/img/placeholder.svg';
        }
        if (!raw.includes('..')) {
            return `/${raw.replace(/^\/+/, '')}`;
        }
        return '/img/placeholder.svg';
    }

    function safeImageUrl(url) {
        return escapeHtml(normalizeSafeImageUrl(url));
    }

    function positionNotifications() {
        const notifications = document.querySelectorAll('.notification.show');
        notifications.forEach((notification, index) => {
            notification.style.top = `${index * (notification.offsetHeight + 10)}px`;
        });
    }

    function hideNotification(id) {
        const notification = document.getElementById(id);
        if (notification) {
            notification.classList.remove('show');
            notification.classList.add('hide');
            setTimeout(() => notification.remove(), 500);
        }
    }

    function showNotification(isSuccess, message) {
        const notificationContainer = document.querySelector('.notification-container');
        if (!notificationContainer) return;

        const notificationId = 'notification-' + Date.now();
        const notificationClass = isSuccess ? 'success' : 'error';
        const iconClass = isSuccess ? 'fa-check-circle' : 'fa-exclamation-circle';
        const duration = isSuccess ? 3000 : 5000;

        const notificationHTML = `
            <div id="${notificationId}" class="notification ${notificationClass}">
                <i class="fas ${iconClass} notification-icon"></i>
                <span>${escapeHtml(message)}</span>
                <span class="notification-close" onclick="hideNotification('${notificationId}')">
                    <i class="fas fa-times"></i>
                </span>
                <div class="notification-progress">
                    <div class="notification-progress-bar"></div>
                </div>
            </div>
        `;

        notificationContainer.insertAdjacentHTML('afterbegin', notificationHTML);
        const notification = document.getElementById(notificationId);
        const progressBar = notification.querySelector('.notification-progress-bar');

        setTimeout(() => {
            notification.classList.add('show');
            positionNotifications();
        }, 100);

        setTimeout(() => {
            hideNotification(notificationId);
        }, duration);

        notification.addEventListener('mouseenter', () => {
            if (progressBar) progressBar.style.animationPlayState = 'paused';
        });

        notification.addEventListener('mouseleave', () => {
            if (progressBar) progressBar.style.animationPlayState = 'running';
        });
    }

    function updateCartCount(count) {
        const cartCountElement = document.querySelector('.cart-count');
        if (cartCountElement) {
            cartCountElement.textContent = count;
            cartCountElement.style.display = count > 0 ? 'inline-block' : 'none';
        }
    }

    function updateSizeOptions(availableSizes) {
        const sizeOptionsContainer = document.getElementById('sizeOptionsContainer');
        if (!sizeOptionsContainer) return;
        sizeOptionsContainer.innerHTML = '';

        if (!availableSizes || availableSizes.length === 0) {
            sizeOptionsContainer.innerHTML = '<p>Currently out of stock</p>';
            return;
        }

        const allSizes = ['S', 'M', 'L', 'XL', 'XXL', 'XXXL'];
        const topRow = allSizes.slice(0, 3);
        const bottomRow = allSizes.slice(3, 6);

        const createSizeOption = (size, isAvailable) => {
            const sizeOption = document.createElement('div');
            sizeOption.className = `size-option ${isAvailable ? '' : 'disabled'}`;
            sizeOption.textContent = size;
            sizeOption.dataset.size = size;

            if (isAvailable) {
                sizeOption.addEventListener('click', function () {
                    document.querySelectorAll('.size-option').forEach(opt => opt.classList.remove('active'));
                    this.classList.add('active');
                    selectedSize = this.dataset.size;
                    document.getElementById('confirmAddToCart').disabled = false;
                    maxQuantity = 10;
                    document.getElementById('quantityInput').max = maxQuantity;
                    document.getElementById('stockInfo').textContent = `Max ${maxQuantity} available`;
                });
            }

            return sizeOption;
        };

        const topRowDiv = document.createElement('div');
        topRowDiv.className = 'size-row';
        topRow.forEach(size => topRowDiv.appendChild(createSizeOption(size, availableSizes.includes(size))));

        const bottomRowDiv = document.createElement('div');
        bottomRowDiv.className = 'size-row';
        bottomRow.forEach(size => bottomRowDiv.appendChild(createSizeOption(size, availableSizes.includes(size))));

        sizeOptionsContainer.appendChild(topRowDiv);
        sizeOptionsContainer.appendChild(bottomRowDiv);
    }

    function showSizeModal(productId) {
        currentProductId = productId;
        selectedSize = null;
        document.getElementById('quantityInput').value = 1;
        document.getElementById('confirmAddToCart').disabled = true;
        document.getElementById('stockInfo').textContent = '';

        const sizeOptionsContainer = document.getElementById('sizeOptionsContainer');
        sizeOptionsContainer.innerHTML = '<p>Loading sizes...</p>';

        document.getElementById('sizeModal').classList.add('active');

        fetch(`/Customer/Home/GetProductSizes?productId=${productId}`)
            .then(response => response.json())
            .then(data => {
                if (data.success) {
                    updateSizeOptions(data.sizes);
                } else {
                    const msg = document.createElement('p');
                    msg.textContent = data.message || 'No sizes available';
                    sizeOptionsContainer.replaceChildren(msg);
                }
            })
            .catch(error => {
                sizeOptionsContainer.innerHTML = '<p>Error loading sizes</p>';
                console.error('Error:', error);
            });
    }

    function hideSizeModal() {
        const modal = document.getElementById('sizeModal');
        if (modal) modal.classList.remove('active');
    }

    function showQuickViewModal(productId) {
        fetch(`/Customer/Home/GetProductDetails?productId=${productId}`)
            .then(response => response.json())
            .then(data => {
                if (data.success) {
                    const product = data.product;
                    document.getElementById('quickViewProductName').textContent = product.productName || 'Product Name';
                    const qvImg = document.getElementById('quickViewProductImage');
                    qvImg.onerror = function () {
                        this.onerror = null;
                        this.src = '/img/placeholder.svg';
                    };
                    qvImg.src = normalizeSafeImageUrl(product.imgUrl);
                    document.getElementById('quickViewPrice').textContent = `$${parseFloat(product.productPrice || 0).toFixed(2)}`;
                    document.getElementById('quickViewDescription').textContent = product.description || 'No description available';

                    const ratingContainer = document.getElementById('quickViewRating');
                    const rating = product.productRating || 0;
                    ratingContainer.innerHTML = Array(5).fill().map((_, i) =>
                        i < rating ? '<i class="fas fa-star"></i>' : '<i class="far fa-star"></i>'
                    ).join('');

                    const colorTextEl = document.getElementById('quickViewColorText');
                    if (colorTextEl) {
                        colorTextEl.textContent = product.color || 'Not specified';
                    }

                    const quantityInput = document.getElementById('quickViewQuantityInput');
                    quantityInput.value = 1;

                    const sizes = product.availableSizes || ['S', 'M', 'L'];
                    const sizeContainer = document.getElementById('quickViewSizes');
                    sizeContainer.replaceChildren(...sizes.map(size => {
                        const opt = document.createElement('div');
                        opt.className = 'size-option';
                        opt.dataset.size = String(size);
                        opt.textContent = String(size);
                        return opt;
                    }));

                    const firstSizeOption = sizeContainer.querySelector('.size-option');
                    if (firstSizeOption) {
                        firstSizeOption.classList.add('selected');
                        selectedQuickViewSize = firstSizeOption.dataset.size;
                    }

                    document.querySelectorAll('#quickViewSizes .size-option').forEach(option => {
                        option.addEventListener('click', function () {
                            document.querySelectorAll('#quickViewSizes .size-option').forEach(opt => opt.classList.remove('selected'));
                            this.classList.add('selected');
                            selectedQuickViewSize = this.dataset.size;
                        });
                    });

                    const incrementBtn = document.getElementById('quickViewIncrementQty');
                    const decrementBtn = document.getElementById('quickViewDecrementQty');
                    const newIncrementBtn = incrementBtn.cloneNode(true);
                    const newDecrementBtn = decrementBtn.cloneNode(true);
                    incrementBtn.parentNode.replaceChild(newIncrementBtn, incrementBtn);
                    decrementBtn.parentNode.replaceChild(newDecrementBtn, decrementBtn);

                    newIncrementBtn.addEventListener('click', function () {
                        const currentValue = parseInt(quantityInput.value, 10) || 1;
                        if (currentValue < 10) quantityInput.value = currentValue + 1;
                    });

                    newDecrementBtn.addEventListener('click', function () {
                        const currentValue = parseInt(quantityInput.value, 10) || 1;
                        if (currentValue > 1) quantityInput.value = currentValue - 1;
                    });

                    document.getElementById('quickViewAddToCart').onclick = () => addToCartFromQuickView(productId);
                    document.getElementById('quickViewModal').classList.add('active');
                } else {
                    showNotification(false, 'Failed to load product details: ' + data.message);
                }
            })
            .catch(error => {
                showNotification(false, 'Error loading product details');
                console.error('Fetch error:', error);
            });
    }

    function hideQuickViewModal() {
        const modal = document.getElementById('quickViewModal');
        if (modal) modal.classList.remove('active');
    }

    function bounceProductCartButton(productId) {
        const cartButton = document.querySelector(`.pro-cart-button[data-product-id="${productId}"]`)
            || document.querySelector(`.pro-cart-button[onclick*="${productId}"]`);
        if (cartButton) {
            cartButton.classList.add('bounce-effect');
            setTimeout(() => cartButton.classList.remove('bounce-effect'), 1000);
        }
    }

    function addToCartFromQuickView(productId) {
        if (!selectedQuickViewSize) {
            showNotification(false, 'Please select a size');
            return;
        }

        const quantity = parseInt(document.getElementById('quickViewQuantityInput').value, 10) || 1;
        const form = document.querySelector(`.add-to-cart-form[data-product-id="${productId}"]`);
        if (!form) {
            showNotification(false, 'Error: Product form not found');
            return;
        }

        const formData = new FormData(form);
        formData.set('size', selectedQuickViewSize);
        formData.set('quantity', quantity);

        fetch(getAddToCartUrl(), {
            method: 'POST',
            body: formData
        })
            .then(response => response.json())
            .then(data => {
                showNotification(data.success, data.message || (data.success ? 'Item added to cart' : 'Product not found or failed to add item'));
                if (data.success) {
                    bounceProductCartButton(productId);
                    if (data.cartCount !== undefined) {
                        updateCartCount(data.cartCount);
                    }
                    hideQuickViewModal();
                }
            })
            .catch(error => {
                showNotification(false, 'You must log in to add items to cart');
                console.error('Error adding to cart:', error);
            });
    }

    function initSizeModalListeners() {
        const incrementBtn = document.getElementById('incrementQty');
        const decrementBtn = document.getElementById('decrementQty');
        const quantityInput = document.getElementById('quantityInput');
        const confirmBtn = document.getElementById('confirmAddToCart');
        const sizeModal = document.getElementById('sizeModal');

        if (incrementBtn && quantityInput) {
            incrementBtn.addEventListener('click', function () {
                const currentValue = parseInt(quantityInput.value, 10) || 1;
                if (currentValue < maxQuantity) quantityInput.value = currentValue + 1;
            });
        }

        if (decrementBtn && quantityInput) {
            decrementBtn.addEventListener('click', function () {
                const currentValue = parseInt(quantityInput.value, 10) || 1;
                if (currentValue > 1) quantityInput.value = currentValue - 1;
            });
        }

        if (quantityInput) {
            quantityInput.addEventListener('change', function () {
                const value = parseInt(this.value, 10);
                if (isNaN(value) || value < 1) {
                    this.value = 1;
                } else if (value > maxQuantity) {
                    this.value = maxQuantity;
                }
            });
        }

        if (confirmBtn) {
            confirmBtn.addEventListener('click', function () {
                if (currentProductId && selectedSize) {
                    const quantity = parseInt(document.getElementById('quantityInput').value, 10) || 1;
                    document.getElementById(`size-${currentProductId}`).value = selectedSize;
                    document.getElementById(`quantity-${currentProductId}`).value = quantity;

                    const form = document.querySelector(`.add-to-cart-form[data-product-id="${currentProductId}"]`);
                    const formData = new FormData(form);
                    const targetProductId = currentProductId;

                    hideSizeModal();

                    fetch(getAddToCartUrl(), {
                        method: 'POST',
                        body: formData
                    })
                        .then(response => response.json())
                        .then(data => {
                            showNotification(data.success, data.message || (data.success ? 'Item added to cart' : 'Failed to add item'));
                            if (data.success) {
                                bounceProductCartButton(targetProductId);
                                if (data.cartCount !== undefined) {
                                    updateCartCount(data.cartCount);
                                }
                            }
                        })
                        .catch(() => {
                            showNotification(false, 'You must log in to add items to cart');
                        });
                }
            });
        }

        if (sizeModal) {
            sizeModal.addEventListener('click', function (e) {
                if (e.target === this) hideSizeModal();
            });
        }
    }

    initSizeModalListeners();

    window.escapeHtml = escapeHtml;
    window.safeImageUrl = safeImageUrl;
    window.showNotification = showNotification;
    window.positionNotifications = positionNotifications;
    window.hideNotification = hideNotification;
    window.updateCartCount = updateCartCount;
    window.showSizeModal = showSizeModal;
    window.hideSizeModal = hideSizeModal;
    window.showQuickViewModal = showQuickViewModal;
    window.hideQuickViewModal = hideQuickViewModal;
    window.addToCartFromQuickView = addToCartFromQuickView;
})(window, document);
