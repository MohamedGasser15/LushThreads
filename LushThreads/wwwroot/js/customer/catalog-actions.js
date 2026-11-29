    // Size Selection Modal Functions
    let currentProductId = null;
    let selectedSize = null;

    function showSizeModal(productId) {
        currentProductId = productId;
        selectedSize = null;
        document.getElementById('confirmAddToCart').disabled = true;

        const sizeOptionsContainer = document.getElementById('sizeOptionsContainer');
        sizeOptionsContainer.innerHTML = '<p>Loading sizes...</p>';

        document.getElementById('sizeModal').classList.add('active');

        fetch(`/Customer/Home/GetProductSizes?productId=${productId}`)
            .then(response => response.json())
            .then(data => {
                if (data.success) {
                    updateSizeOptions(data.sizes);
                } else {
                    sizeOptionsContainer.innerHTML = `<p>${data.message || 'Error loading sizes'}</p>`;
                }
            })
            .catch(error => {
                sizeOptionsContainer.innerHTML = '<p>Error loading sizes</p>';
            });
    }

    function updateSizeOptions(availableSizes) {
        const sizeOptionsContainer = document.getElementById('sizeOptionsContainer');
        sizeOptionsContainer.innerHTML = '';

        if (!availableSizes || availableSizes.length === 0) {
            sizeOptionsContainer.innerHTML = '<p>This product is currently out of stock</p>';
            document.getElementById('confirmAddToCart').disabled = true;
        } else {
            const allSizes = ['S', 'M', 'L', 'XL', 'XXL', 'XXXL'];
            allSizes.forEach(size => {
                const isAvailable = availableSizes.includes(size);
                const sizeOption = document.createElement('div');
                sizeOption.className = `size-option ${isAvailable ? '' : 'disabled'}`;
                sizeOption.textContent = size;
                sizeOption.dataset.size = size;

                if (isAvailable) {
                    sizeOption.addEventListener('click', function() {
                        document.querySelectorAll('.size-option').forEach(opt => opt.classList.remove('active'));
                        this.classList.add('active');
                        selectedSize = this.dataset.size;
                        document.getElementById('confirmAddToCart').disabled = false;
                    });
                }

                sizeOptionsContainer.appendChild(sizeOption);
            });
        }
    }

    function hideSizeModal() {
        document.getElementById('sizeModal').classList.remove('active');
    }

    // Add to cart functionality
    document.getElementById('confirmAddToCart').addEventListener('click', function() {
        if (currentProductId && selectedSize) {
            document.getElementById(`size-${currentProductId}`).value = selectedSize;
            const form = document.querySelector(`.add-to-cart-form[data-product-id="${currentProductId}"]`);
            const formData = new FormData(form);

            hideSizeModal();

            fetch((window.LushThreadsCatalogConfig && window.LushThreadsCatalogConfig.addToCartUrl) || "/Customer/Cart/AddToCart", {
                method: 'POST',
                body: formData,
                headers: {
                    'RequestVerificationToken': document.querySelector('input[name="__RequestVerificationToken"]').value
                }
            })
            .then(response => response.json())
            .then(data => {
                showNotification(data.success, data.message || (data.success ? "Item added to cart" : "Failed to add item"));

                if (data.success) {
                    // Bounce effect on cart button
                    const cartButton = document.querySelector(`.pro-cart-button[onclick*="${currentProductId}"]`);
                    if (cartButton) {
                        cartButton.classList.add('bounce-effect');
                        setTimeout(() => cartButton.classList.remove('bounce-effect'), 1000);
                    }

                    // Update cart count if available
                    if (data.cartCount !== undefined) {
                        updateCartCount(data.cartCount);
                    }
                }
            })
            .catch(error => {
                showNotification(false, "You must log in to add this item to your cart.");
            });
        }
    });

    // Notification functions
    function showNotification(isSuccess, message) {
        const notificationContainer = document.querySelector('.notification-container');
        const notificationId = 'notification-' + Date.now();
        const notificationClass = isSuccess ? 'success' : 'error';
        const iconClass = isSuccess ? 'fa-check-circle' : 'fa-exclamation-circle';
        const duration = isSuccess ? 3000 : 5000;

        const notificationHTML = `
            <div id="${notificationId}" class="notification ${notificationClass}">
                <i class="fas ${iconClass} notification-icon"></i>
                <span>${message}</span>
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

        // Reset animation
        progressBar.style.animation = 'none';
        void progressBar.offsetWidth; // Trigger reflow
        progressBar.style.animation = `progress ${duration/1000}s linear forwards`;

        // Show notification
        setTimeout(() => {
            notification.classList.add('show');
            positionNotifications();
        }, 100);

        // Auto-hide
        const autoHide = setTimeout(() => {
            hideNotification(notificationId);
        }, duration);

        // Pause on hover
        notification.addEventListener('mouseenter', () => {
            clearTimeout(autoHide);
            progressBar.style.animationPlayState = 'paused';
        });

        notification.addEventListener('mouseleave', () => {
            const remainingWidth = 1 - (progressBar.offsetWidth / progressBar.parentElement.offsetWidth);
            const remainingTime = remainingWidth * duration;

            progressBar.style.animationPlayState = 'running';
            setTimeout(() => {
                hideNotification(notificationId);
            }, remainingTime);
        });
    }

    function positionNotifications() {
        const notifications = document.querySelectorAll('.notification.show');
        let topPosition = 0;

        notifications.forEach(notification => {
            notification.style.top = `${topPosition}px`;
            topPosition += notification.offsetHeight + 10;
        });
    }

    window.hideNotification = function(id) {
        const notification = document.getElementById(id);
        if (notification) {
            notification.classList.remove('show');
            notification.classList.add('hide');

            setTimeout(() => {
                notification.remove();
                positionNotifications();
            }, 500);
        }
    };

    // Function to update cart count in navbar
    function updateCartCount(count) {
        const cartCountElement = document.querySelector('.cart-count');
        if (cartCountElement) {
            cartCountElement.textContent = count;
            cartCountElement.style.display = count > 0 ? 'inline-block' : 'none';
        }
    }

    // Close modal when clicking outside
    document.getElementById('sizeModal').addEventListener('click', function(e) {
        if (e.target === this) {
            hideSizeModal();
        }
    });

    // Show initial notifications from server
    document.addEventListener('DOMContentLoaded', function() {
    if (window.LushThreadsCatalogConfig) {
        if (window.LushThreadsCatalogConfig.showSuccessMessage) {
            showNotification(true, "Item added to cart successfully!");
        }
        if (window.LushThreadsCatalogConfig.showErrorMessage && window.LushThreadsCatalogConfig.errorMessage) {
            showNotification(false, window.LushThreadsCatalogConfig.errorMessage);
        }
    }
    });
