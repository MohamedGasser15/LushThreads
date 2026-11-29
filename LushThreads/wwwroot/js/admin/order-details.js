        // DOM Ready Handler
        document.addEventListener('DOMContentLoaded', function() {
            initializePage();
        });

        function initializePage() {
            // Initialize notifications
            initNotifications();

            // Setup modal event listeners
            setupModals();

            // Setup notification type change handler
            setupNotificationTypeHandler();
        }

        // Modal Management
        function showModal(modalId) {
            const modal = document.getElementById(modalId);
            if (modal) {
                modal.classList.remove('hidden');
                document.body.style.overflow = 'hidden';
            }
        }

        function hideModal(modalId) {
            const modal = document.getElementById(modalId);
            if (modal) {
                modal.classList.add('hidden');
                document.body.style.overflow = '';
            }
        }

        function setupModals() {
            // Close modals when clicking outside content
            document.querySelectorAll('.fixed.inset-0').forEach(modal => {
                modal.addEventListener('click', function(e) {
                    if (e.target === this) {
                        hideModal(this.id);
                    }
                });
            });

            // Close modals with Escape key
            document.addEventListener('keydown', function(e) {
                if (e.key === 'Escape') {
                    document.querySelectorAll('.fixed.inset-0').forEach(modal => {
                        if (!modal.classList.contains('hidden')) {
                            hideModal(modal.id);
                        }
                    });
                }
            });
        }

        // Notification System
        function initNotifications() {
            // Handle notification type changes
            document.getElementById('notificationType')?.addEventListener('change', function() {
                const messageField = document.getElementById('messageField');
                if (this.value === 'other') {
                    messageField.classList.remove('hidden');
                } else {
                    messageField.classList.add('hidden');
                }
            });
        }

        function setupNotificationTypeHandler() {
            const notificationType = document.getElementById('notificationType');
            if (notificationType) {
                notificationType.addEventListener('change', function() {
                    const messageField = document.getElementById('messageField');
                    if (this.value === 'other') {
                        messageField.classList.remove('hidden');
                    } else {
                        messageField.classList.add('hidden');
                    }
                });
            }
        }

        // Order Actions
        function sendCustomerNotification() {
            const type = document.getElementById('notificationType')?.value;
            const message = type === 'other' ? document.getElementById('notificationMessage')?.value : '';
            const sendBtn = document.querySelector('#notificationModal [onclick="sendCustomerNotification()"]');

            if (!sendBtn) return;

            const originalText = sendBtn.innerHTML;
            sendBtn.innerHTML = '<i class="fas fa-spinner fa-spin mr-1 sm:mr-2 text-xs"></i>Sending...';
            sendBtn.disabled = true;

            fetch('/Admin/Orders/SendNotification', {
                method: 'POST',
                headers: {
                    'Content-Type': 'application/json',
                    'X-CSRF-TOKEN': document.querySelector('[name="__RequestVerificationToken"]')?.value || ''
                },
                body: JSON.stringify({
                    orderId: (window.LushThreadsOrderDetailsConfig && window.LushThreadsOrderDetailsConfig.orderId) || 0,
                    notificationType: type,
                    message: message
                })
            })
            .then(handleNotificationResponse)
            .catch(handleNotificationError)
            .finally(() => {
                sendBtn.innerHTML = originalText;
                sendBtn.disabled = false;
            });
        }

        function handleNotificationResponse(response) {
            if (!response.ok) throw new Error('Network response was not ok');
            return response.json().then(data => {
                if (data.success) {
                    showToast('Notification sent successfully!', 'success');
                    hideModal('notificationModal');
                } else {
                    showToast(data.message || 'Failed to send notification', 'error');
                }
            });
        }

        function handleNotificationError(error) {
            console.error('Error:', error);
            showToast('An error occurred while sending notification', 'error');
        }

        function printInvoice() {
            window.print();
        }

        // Utility Functions
        function copyOrderNumber(orderNumber) {
            navigator.clipboard.writeText(orderNumber).then(() => {
                showToast('Order number copied to clipboard!', 'success');
            }).catch(err => {
                console.error('Failed to copy: ', err);
                showToast('Failed to copy order number', 'error');
            });
        }

        function confirmCancel() {
            return confirm('Are you sure you want to cancel this order? This action cannot be undone.');
        }

        function confirmRefund() {
            return confirm('Are you sure you want to process a refund for this order?');
        }

        function showToast(message, type) {
            // Implement your toast notification system here
            console.log(`${type}: ${message}`);
        }

        // Make functions available globally
        window.showModal = showModal;
        window.hideModal = hideModal;
        window.sendCustomerNotification = sendCustomerNotification;
        window.printInvoice = printInvoice;
        window.copyOrderNumber = copyOrderNumber;
        window.confirmCancel = confirmCancel;
        window.confirmRefund = confirmRefund;
