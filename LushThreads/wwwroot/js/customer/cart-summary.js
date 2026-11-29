        let selectedPaymentMethod = (window.LushThreadsSummaryConfig && window.LushThreadsSummaryConfig.selectedPaymentMethod) || '';
        let shippingInfo = {};

        // Initialize notifications
        document.addEventListener('DOMContentLoaded', function() {
            // Show success notification if exists
            const successNotification = document.getElementById('successNotification');
            if (successNotification) {
                showNotification(successNotification);
            }

            // Show error notification if exists
            const errorNotification = document.getElementById('errorNotification');
            if (errorNotification) {
                showNotification(errorNotification);
            }
        });

        function showNotification(notification) {
            notification.classList.add('show');

            // Auto-hide after 5 seconds (longer for errors)
            const hideTime = notification.classList.contains('error') ? 5000 : 3000;
            const autoHide = setTimeout(() => {
                hideNotification(notification.id);
            }, hideTime);

            // Pause on hover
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

        function updatePaymentMethod(method) {
            selectedPaymentMethod = method;
            document.getElementById('selectedPaymentMethod').textContent =
                method === 'cash' ? 'Cash on Delivery' : 'Credit/Debit Card';

            // Update the UI immediately
            document.querySelectorAll('input[name="PaymentMethod"]').forEach(radio => {
                const parentDiv = radio.nextElementSibling;
                if (radio.value === method) {
                    parentDiv.classList.add('border-[#088178]', 'bg-[#088178]');
                    parentDiv.innerHTML = `
                        <svg class="h-3 w-3 text-white" viewBox="0 0 20 20" fill="currentColor">
                            <path fill-rule="evenodd" d="M16.707 5.293a1 1 0 010 1.414l-8 8a1 1 0 01-1.414 0l-4-4a1 1 0 011.414-1.414L8 12.586l7.293-7.293a1 1 0 011.414 0z" clip-rule="evenodd" />
                        </svg>
                    `;
                } else {
                    parentDiv.classList.remove('border-[#088178]', 'bg-[#088178]');
                    parentDiv.innerHTML = '';
                }
            });
        }

        function validateAndShowConfirmation() {
            // Collect shipping info
            shippingInfo = {
                Name: document.querySelector('[name="OrderHeader.Name"]').value,
                PhoneNumber: document.querySelector('[name="OrderHeader.PhoneNumber"]').value,
                StreetAddress: document.querySelector('[name="OrderHeader.StreetAddress"]').value,
                Country: document.querySelector('[name="OrderHeader.Country"]').value,
                PostalCode: document.querySelector('[name="OrderHeader.PostalCode"]').value
            };

            // Validate shipping info
            let isValid = true;
            Object.keys(shippingInfo).forEach(key => {
                const field = document.querySelector(`[name="OrderHeader.${key}"]`);
                if (!field.value.trim()) {
                    isValid = false;
                    field.classList.add('border-error');
                    field.addEventListener('input', function() {
                        this.classList.remove('border-error');
                    });
                }
            });

            if (!isValid) {
                Swal.fire({
                    title: 'Missing Information',
                    text: 'Please fill in all required shipping information',
                    icon: 'error',
                    confirmButtonText: 'OK',
                    confirmButtonColor: '#ef4444'
                });
                return;
            }

            // Validate payment method
            if (!selectedPaymentMethod) {
                Swal.fire({
                    title: 'Payment Method Required',
                    text: 'Please select a payment method',
                    icon: 'error',
                    confirmButtonText: 'OK',
                    confirmButtonColor: '#ef4444'
                });
                return;
            }

            document.getElementById('paymentConfirmationModal').classList.remove('hidden');
        }

        function submitOrder() {
            // Create a form dynamically
            const form = document.createElement('form');
            form.method = 'post';
            form.action = (window.LushThreadsSummaryConfig && window.LushThreadsSummaryConfig.summaryUrl) || '/Customer/Cart/Summary';

            // Add CSRF token
            const csrfToken = document.createElement('input');
            csrfToken.type = 'hidden';
            csrfToken.name = '__RequestVerificationToken';
            csrfToken.value = document.querySelector('input[name="__RequestVerificationToken"]').value;
            form.appendChild(csrfToken);

            // Add payment method
            const paymentMethod = document.createElement('input');
            paymentMethod.type = 'hidden';
            paymentMethod.name = 'selectedPaymentMethod';
            paymentMethod.value = selectedPaymentMethod;
            form.appendChild(paymentMethod);

            // Add final submission flag
            const finalSubmission = document.createElement('input');
            finalSubmission.type = 'hidden';
            finalSubmission.name = 'isFinalSubmission';
            finalSubmission.value = 'true';
            form.appendChild(finalSubmission);

            // Add shipping info
            Object.keys(shippingInfo).forEach(key => {
                const input = document.createElement('input');
                input.type = 'hidden';
                input.name = `OrderHeader.${key}`;
                input.value = shippingInfo[key];
                form.appendChild(input);
            });

            // Submit the form
            document.body.appendChild(form);
            form.submit();
        }

        function hideModal(modalId) {
            document.getElementById(modalId).classList.add('hidden');
        }

        // Close modal when clicking outside
        window.addEventListener('click', function(event) {
            if (event.target.id === 'paymentConfirmationModal') {
                hideModal('paymentConfirmationModal');
            }
        });
