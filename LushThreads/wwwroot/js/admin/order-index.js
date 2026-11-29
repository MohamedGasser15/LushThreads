    // DOM Elements
    const tableBody = document.getElementById('tableBody');
    const searchInput = document.getElementById('searchInput');
    const rowsPerPage = document.getElementById('rowsPerPage');
    const paginationInfo = document.getElementById('paginationInfo');
    const pageNumbers = document.getElementById('pageNumbers');
    const prevPage = document.getElementById('prevPage');
    const nextPage = document.getElementById('nextPage');
    const firstPage = document.getElementById('firstPage');
    const lastPage = document.getElementById('lastPage');
    const prevPageMobile = document.getElementById('prevPageMobile');
    const nextPageMobile = document.getElementById('nextPageMobile');
    const filterAll = document.getElementById('filterAll');
    const filterPending = document.getElementById('filterPending');
    const filterApproved = document.getElementById('filterApproved');
    const filterInProgress = document.getElementById('filterInProgress');

    // State
    let currentPage = 1;
    let rowsPerPageValue = 10;
    let allOrders = Array.from(tableBody.querySelectorAll('tr'));
    let filteredOrders = [...allOrders];
    let sortColumn = null;
    let sortDirection = 1; // 1 for ascending, -1 for descending

    // Initialize
    function init() {
        updateTable();
        setupEventListeners();
    }

    // Event Listeners
    function setupEventListeners() {
        searchInput.addEventListener('input', handleSearch);
        rowsPerPage.addEventListener('change', handleRowsPerPageChange);
        prevPage.addEventListener('click', () => changePage(-1));
        nextPage.addEventListener('click', () => changePage(1));
        firstPage.addEventListener('click', () => goToPage(1));
        lastPage.addEventListener('click', () => goToPage(Math.ceil(filteredOrders.length / rowsPerPageValue)));
        prevPageMobile.addEventListener('click', () => changePage(-1));
        nextPageMobile.addEventListener('click', () => changePage(1));
        filterAll.addEventListener('click', () => filterOrders('All'));
        filterPending.addEventListener('click', () => filterOrders('Pending'));
        filterApproved.addEventListener('click', () => filterOrders('Approved'));
        filterInProgress.addEventListener('click', () => filterOrders('InProgress'));
    }

    // Search Functionality
    function handleSearch() {
        const searchTerm = searchInput.value.toLowerCase();
        filteredOrders = allOrders.filter(row => {
            const orderId = row.querySelector('.sm\\:table-cell:first-child')?.textContent?.toLowerCase() ||
                            row.querySelector('div.font-medium')?.textContent?.replace('Order #', '')?.toLowerCase() || '';
            const customerName = row.querySelector('.sm\\:table-cell:nth-child(2)')?.textContent?.toLowerCase() ||
                               row.querySelector('div.text-sm.text-gray-500:first-of-type')?.textContent?.toLowerCase() || '';

            return orderId.includes(searchTerm) || customerName.includes(searchTerm);
        });
        currentPage = 1;
        updateTable();
    }

    // Filter Functionality
    function filterOrders(status) {
        // Reset all button styles
        [filterAll, filterPending, filterApproved, filterInProgress].forEach(btn => {
            btn.classList.remove('text-white', 'bg-primary');
        });

        const activeButton = {
            'All': filterAll,
            'Pending': filterPending,
            'Approved': filterApproved,
            'InProgress': filterInProgress
        }[status];

        // Reset ALL buttons to their original colors first
        filterAll.classList.remove('text-white', 'bg-primary');
        filterAll.classList.add('bg-primary', 'text-white'); // Special case for "All" button

        filterPending.classList.remove('text-white', 'bg-primary');
        filterPending.classList.add('bg-yellow-100', 'text-yellow-800');

        filterApproved.classList.remove('text-white', 'bg-primary');
        filterApproved.classList.add('bg-green-100', 'text-green-800');

        filterInProgress.classList.remove('text-white', 'bg-primary');
        filterInProgress.classList.add('bg-blue-100', 'text-blue-800');

        // Now apply active state to the selected button
        if (activeButton) {
            activeButton.classList.remove(
                'bg-yellow-100', 'text-yellow-800',
                'bg-green-100', 'text-green-800',
                'bg-blue-100', 'text-blue-800'
            );
            activeButton.classList.add('text-white', 'bg-primary');
        }

        if (status === 'All') {
            filteredOrders = [...allOrders];
        } else {
            filteredOrders = allOrders.filter(row => {
                const statusElement = row.querySelector('.sm\\:table-cell:nth-child(4) span') ||
                                    row.querySelector('span.px-2');
                const rowStatus = statusElement?.textContent?.trim();

                if (status === 'InProgress') {
                    return rowStatus === 'In Progress';
                }
                return rowStatus === status;
            });
        }

        currentPage = 1;
        updateTable();
    }

    // Pagination
    function handleRowsPerPageChange() {
        rowsPerPageValue = parseInt(rowsPerPage.value);
        currentPage = 1;
        updateTable();
    }

    function changePage(delta) {
        const newPage = currentPage + delta;
        const totalPages = Math.ceil(filteredOrders.length / rowsPerPageValue);

        if (newPage > 0 && newPage <= totalPages) {
            currentPage = newPage;
            updateTable();
        }
    }

    function goToPage(page) {
        const totalPages = Math.ceil(filteredOrders.length / rowsPerPageValue);

        if (page > 0 && page <= totalPages) {
            currentPage = page;
            updateTable();
        }
    }

    // Update Table Display
    function updateTable() {
        const startIndex = (currentPage - 1) * rowsPerPageValue;
        const endIndex = startIndex + rowsPerPageValue;
        const paginatedOrders = filteredOrders.slice(startIndex, endIndex);

        // Clear table
        tableBody.innerHTML = '';

        // Add filtered/sorted rows
        paginatedOrders.forEach(row => tableBody.appendChild(row.cloneNode(true)));

        // Update pagination info
        updatePaginationInfo();

        // Update pagination controls
        updatePaginationControls();
    }

    function updatePaginationInfo() {
        const startItem = (currentPage - 1) * rowsPerPageValue + 1;
        const endItem = Math.min(currentPage * rowsPerPageValue, filteredOrders.length);

        paginationInfo.innerHTML = `
            Showing <span class="font-medium">${startItem}</span> to <span class="font-medium">${endItem}</span> of
            <span class="font-medium">${filteredOrders.length}</span> results
        `;
    }

    function updatePaginationControls() {
        const totalPages = Math.ceil(filteredOrders.length / rowsPerPageValue);

        // Clear existing page numbers
        pageNumbers.innerHTML = '';

        // Determine which pages to show (max 5 pages at a time)
        let startPage = Math.max(1, currentPage - 2);
        let endPage = Math.min(totalPages, currentPage + 2);

        if (currentPage <= 3) {
            endPage = Math.min(5, totalPages);
        }
        if (currentPage >= totalPages - 2) {
            startPage = Math.max(1, totalPages - 4);
        }

        // Add page number buttons
        for (let i = startPage; i <= endPage; i++) {
            const pageBtn = document.createElement('button');
            pageBtn.className = `relative inline-flex items-center px-3 sm:px-4 py-1.5 sm:py-2 border text-xs sm:text-sm font-medium transition-colors duration-200 ${
                i === currentPage
                    ? 'z-10 bg-primary border-primary text-white'
                    : 'bg-white border-gray-300 text-gray-500 hover:bg-gray-50'
            }`;
            pageBtn.textContent = i;
            pageBtn.addEventListener('click', () => goToPage(i));
            pageNumbers.appendChild(pageBtn);
        }

        // Enable/disable navigation buttons
        prevPage.disabled = currentPage === 1;
        nextPage.disabled = currentPage === totalPages;
        firstPage.disabled = currentPage === 1;
        lastPage.disabled = currentPage === totalPages;
        prevPageMobile.disabled = currentPage === 1;
        nextPageMobile.disabled = currentPage === totalPages;
    }

    // Initialize
    document.addEventListener('DOMContentLoaded', init);
