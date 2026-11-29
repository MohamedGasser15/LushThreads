    // Initialize when DOM is loaded
      document.addEventListener("DOMContentLoaded", function() {
          initializeSearch();
          initializeFilters();
          showExistingNotifications();
      });

      // Search functionality
         function initializeSearch() {
        const searchInput = document.querySelector('input[placeholder="Search orders..."]');
        console.log('Search input found:', searchInput); // Debug

        if (searchInput) {
            searchInput.addEventListener('input', function() {
                console.log('Search term:', this.value); // Debug
                const searchTerm = this.value.toLowerCase();
                const orderCards = document.querySelectorAll('.bg-white.rounded-xl.shadow-xs.border.border-gray-100');
                const filterBar = this.closest('.bg-white.p-5.rounded-xl.shadow-xs.border.border-gray-100');

                console.log('Order cards found:', orderCards.length); // Debug
                console.log('Filter bar found:', filterBar); // Debug

                if (filterBar) {
                    filterBar.style.display = '';
                    console.log('Filter bar display set to default'); // Debug
                }

                orderCards.forEach(card => {
                    const orderText = card.textContent.toLowerCase();
                    const shouldShow = orderText.includes(searchTerm);
                    console.log('Card:', card, 'Visible:', shouldShow); // Debug
                    card.style.display = shouldShow ? '' : 'none';
                });
            });
        }
    }

      // Filter functionality
      function initializeFilters() {
          // Status filter - first select element
          const statusFilter = document.querySelector('.bg-white.p-5.rounded-xl.shadow-xs.border.border-gray-100 select:first-of-type');
          if (statusFilter) {
              statusFilter.addEventListener('change', function() {
                  const status = this.value;
                  filterOrdersByStatus(status);
              });
          }

          // Time period filter - second select element
          const timeFilter = document.querySelector('.bg-white.p-5.rounded-xl.shadow-xs.border.border-gray-100 select:last-of-type');
          if (timeFilter) {
              timeFilter.addEventListener('change', function() {
                  const period = this.value;
                  filterOrdersByDate(period);
              });
          }
      }

      function filterOrdersByStatus(status) {
          const orderCards = document.querySelectorAll('.bg-white.rounded-xl.shadow-xs.border.border-gray-100'); // Select all order cards

          orderCards.forEach(card => {
              if (status === 'All Status') {
                  card.style.display = '';
              } else {
                  // Find the status badge within the card
                  const statusBadge = card.querySelector('.px-3.py-1.rounded-full.text-xs.font-medium');
                  if (statusBadge) {
                      const cardStatus = statusBadge.textContent.trim();
                      card.style.display = cardStatus === status ? '' : 'none';
                  }
              }
          });
      }

      function filterOrdersByDate(period) {
          const now = new Date();
          const orderCards = document.querySelectorAll('.bg-white.rounded-xl.shadow-xs.border.border-gray-100'); // Select all order cards

          orderCards.forEach(card => {
              // Find the order date element - looking for the date after "ORDER PLACED"
              const orderDateElement = card.querySelector('p.text-xs.text-gray-500:contains("ORDER PLACED") + p.text-sm.font-medium.text-gray-800');

              if (orderDateElement) {
                  const dateText = orderDateElement.textContent.trim();
                  const orderDate = new Date(dateText);

                  if (period === 'All Time') {
                      card.style.display = '';
                  } else if (period === 'Last 30 Days') {
                      const thirtyDaysAgo = new Date(now);
                      thirtyDaysAgo.setDate(thirtyDaysAgo.getDate() - 30);
                      card.style.display = orderDate >= thirtyDaysAgo ? '' : 'none';
                  } else if (period === 'Last 6 Months') {
                      const sixMonthsAgo = new Date(now);
                      sixMonthsAgo.setMonth(sixMonthsAgo.getMonth() - 6);
                      card.style.display = orderDate >= sixMonthsAgo ? '' : 'none';
                  } else if (period === '2023') {
                      card.style.display = orderDate.getFullYear() === 2023 ? '' : 'none';
                  }
              }
          });
      }

      // Add a contains polyfill for text matching
      if (!Element.prototype.matches) {
          Element.prototype.matches =
              Element.prototype.msMatchesSelector ||
              Element.prototype.webkitMatchesSelector;
      }

      if (!Element.prototype.closest) {
          Element.prototype.closest = function(s) {
              var el = this;
              if (!document.documentElement.contains(el)) return null;
              do {
                  if (el.matches(s)) return el;
                  el = el.parentElement || el.parentNode;
              } while (el !== null && el.nodeType === 1);
              return null;
          };
      }

      // Helper function for :contains selector
      function contains(selector, text) {
          var elements = document.querySelectorAll(selector);
          return Array.prototype.filter.call(elements, function(element){
              return RegExp(text).test(element.textContent);
          });
      }

    // Show existing notifications from TempData
    function showExistingNotifications() {
        const successNotification = document.getElementById('successNotification');
        if (successNotification) {
            showNotification(successNotification);
        }

        const errorNotification = document.getElementById('errorNotification');
        if (errorNotification) {
            showNotification(errorNotification);
        }
    }

    // Notification functions
    function showNotification(notification) {
        notification.classList.add('show');

        const hideTime = notification.classList.contains('error') ? 5000 : 3000;
        const autoHide = setTimeout(() => {
            hideNotification(notification.id);
        }, hideTime);

        notification.addEventListener('mouseenter', () => {
            clearTimeout(autoHide);
            notification.querySelector('.notification-progress-bar').style.animationPlayState = 'paused';
        });

        notification.addEventListener('mouseleave', () => {
            const progressBar = notification.querySelector('.notification-progress-bar');
            const remainingWidth = 1 - (progressBar.offsetWidth / progressBar.parentElement.offsetWidth);
            const remainingTime = remainingWidth * hideTime;

            progressBar.style.animationPlayState = 'running';
            setTimeout(() => {
                hideNotification(notification.id);
            }, remainingTime);
        });
    }

    window.hideNotification = function(id) {
        const notification = document.getElementById(id);
        if (notification) {
            notification.classList.remove('show');
            notification.classList.add('hide');

            setTimeout(() => {
                notification.remove();
            }, 500);
        }
    };

    // Order details and tracking functions
    function showOrderDetails(orderId) {
        document.querySelectorAll('[id$="-details"], [id$="-tracking"]').forEach(el => {
            el.classList.add('hidden');
        });

        const detailsSection = document.getElementById(`${orderId}-details`);
        if (detailsSection) {
            detailsSection.classList.remove('hidden');
            detailsSection.scrollIntoView({ behavior: 'smooth', block: 'nearest' });
        }
    }

    function showTrackingInfo(orderId) {
        document.querySelectorAll('[id$="-details"], [id$="-tracking"]').forEach(el => {
            el.classList.add('hidden');
        });

        const trackingSection = document.getElementById(`${orderId}-tracking`);
        if (trackingSection) {
            trackingSection.classList.remove('hidden');
            trackingSection.scrollIntoView({ behavior: 'smooth', block: 'nearest' });
        }
    }

    // Buy Again functionality
    async function handleBuyAgain(event, productId) {
        event.preventDefault();

        const form = event.target;
        const button = form.querySelector('button[type="submit"]');
        const originalContent = button.innerHTML;

        // Show loading state
        button.innerHTML = '<i class="fas fa-spinner fa-spin"></i> Adding...';
        button.disabled = true;

        try {
            const formData = new FormData(form);
            const response = await fetch(form.action, {
                method: 'POST',
                body: formData,
                headers: {
                    'RequestVerificationToken': document.querySelector('input[name="__RequestVerificationToken"]').value
                }
            });

            if (!response.ok) {
                throw new Error('Network response was not ok');
            }

            const result = await response.json();

            if (result.success) {
                showCustomNotification(result.message || 'Item added to cart!', 'success');
                updateCartCount(result.cartCount);
            } else {
                throw new Error(result.message || 'Failed to add to cart');
            }
        } catch (error) {
            console.error('Error:', error);
            showCustomNotification(error.message || 'Failed to add to cart', 'error');
        } finally {
            button.innerHTML = originalContent;
            button.disabled = false;
        }

        return false;
    }

    function showCustomNotification(message, type) {
        const container = document.querySelector('.notification-container') || createNotificationContainer();
        const notificationId = `notification-${Date.now()}`;

        const notification = document.createElement('div');
        notification.id = notificationId;
        notification.className = `notification ${type}`;
        notification.innerHTML = `
            <i class="fas ${type === 'success' ? 'fa-check-circle' : 'fa-exclamation-circle'} notification-icon"></i>
            <span>${message}</span>
            <span class="notification-close" onclick="hideNotification('${notificationId}')">
                <i class="fas fa-times"></i>
            </span>
            <div class="notification-progress">
                <div class="notification-progress-bar"></div>
            </div>
        `;

        container.appendChild(notification);
        setTimeout(() => notification.classList.add('show'), 10);

        const hideTime = type === 'error' ? 5000 : 3000;
        const autoHide = setTimeout(() => hideNotification(notificationId), hideTime);

        notification.addEventListener('mouseenter', () => {
            clearTimeout(autoHide);
            notification.querySelector('.notification-progress-bar').style.animationPlayState = 'paused';
        });

        notification.addEventListener('mouseleave', () => {
            const progressBar = notification.querySelector('.notification-progress-bar');
            const remainingWidth = 1 - (progressBar.offsetWidth / progressBar.parentElement.offsetWidth);
            const remainingTime = remainingWidth * hideTime;

            progressBar.style.animationPlayState = 'running';
            setTimeout(() => hideNotification(notificationId), remainingTime);
        });
    }

    function createNotificationContainer() {
        const container = document.createElement('div');
        container.className = 'notification-container';
        document.body.appendChild(container);
        return container;
    }

    function updateCartCount(count) {
        const cartCountElements = document.querySelectorAll('.cart-count, .cart-badge');
        cartCountElements.forEach(el => {
            el.textContent = count;
            el.classList.add('bounce-effect');

            setTimeout(() => {
                el.classList.remove('bounce-effect');
            }, 1000);
        });
    }
    function changePageSize(select) {
        const pageSize = select.value;
        const url = new URL(window.location.href);
        url.searchParams.set('pageSize', pageSize);
        url.searchParams.set('page', 1); // Reset to first page
        window.location.href = url.toString();
    }
        // Add this to your existing script section
    let currentCancelForm = null;

    function confirmCancelOrder(form) {
        currentCancelForm = form;
        showModal('cancelOrderModal');
    }

    function showModal(modalId) {
        document.getElementById(modalId).classList.remove('hidden');
    }

    function hideModal(modalId) {
        document.getElementById(modalId).classList.add('hidden');
    }

    // Handle the confirm button click
    document.getElementById('confirmCancelBtn')?.addEventListener('click', function() {
        if (currentCancelForm) {
            // Show loading state
            const btn = this;
            btn.innerHTML = '<i class="fas fa-spinner fa-spin"></i> Processing...';
            btn.disabled = true;

            // Submit the form
            currentCancelForm.submit();
        }
    });

    // Close modal when clicking outside
    window.addEventListener('click', function(event) {
        if (event.target.id === 'cancelOrderModal') {
            hideModal('cancelOrderModal');
        }
    });
