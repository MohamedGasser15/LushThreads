    function confirmDelete(id, name) {
        const modal = document.createElement('div');
        modal.className = 'fixed inset-0 bg-black bg-opacity-50 flex items-center justify-center z-50 transition-opacity duration-200 opacity-0';
        modal.innerHTML = `
            <div class="bg-white rounded-lg sm:rounded-xl shadow-lg sm:shadow-2xl max-w-xs sm:max-w-md w-full p-4 sm:p-6 transform transition-all duration-200 scale-95">
                <div class="flex items-center mb-3 sm:mb-4">
                    <div class="mx-auto flex-shrink-0 flex items-center justify-center h-10 sm:h-12 w-10 sm:w-12 rounded-full bg-red-100">
                        <i class="fas fa-exclamation-triangle text-red-600 text-lg sm:text-xl"></i>
                    </div>
                </div>
                <div class="text-center">
                    <h3 class="text-base sm:text-lg leading-6 font-medium text-gray-900">Delete Category</h3>
                    <div class="mt-1 sm:mt-2">
                        <p class="text-xs sm:text-sm text-gray-500">
                            Are you sure you want to delete <span id="deleteTargetName" class="font-semibold"></span>? This action cannot be undone.
                        </p>
                    </div>
                </div>
                <div class="mt-4 sm:mt-5 sm:grid sm:grid-cols-2 sm:gap-2 sm:grid-flow-row-dense">
                    <button type="button" id="confirmDelete" class="w-full inline-flex justify-center rounded-lg border border-transparent shadow-sm px-3 sm:px-4 py-1.5 sm:py-2 bg-red-600 text-xs sm:text-sm font-medium text-white hover:bg-red-700 focus:outline-none focus:ring-1 sm:focus:ring-2 focus:ring-offset-1 sm:focus:ring-offset-2 focus:ring-red-500 sm:col-start-2 transition-colors duration-200">
                        Delete
                    </button>
                    <button type="button" id="cancelDelete" class="mt-2 sm:mt-0 w-full inline-flex justify-center rounded-lg border border-gray-300 shadow-sm px-3 sm:px-4 py-1.5 sm:py-2 bg-white text-xs sm:text-sm font-medium text-gray-700 hover:bg-gray-50 focus:outline-none focus:ring-1 sm:focus:ring-2 focus:ring-offset-1 sm:focus:ring-offset-2 focus:ring-primary sm:col-start-1 transition-colors duration-200">
                        Cancel
                    </button>
                </div>
            </div>
        `;
        modal.querySelector('#deleteTargetName').textContent = name;

        document.body.appendChild(modal);

        setTimeout(() => {
            modal.classList.remove('opacity-0');
            modal.querySelector('div').classList.remove('scale-95');
        }, 10);

        modal.querySelector('#confirmDelete').addEventListener('click', () => {
            modal.classList.add('opacity-0');
            modal.querySelector('div').classList.add('scale-95');
            setTimeout(() => {
                const form = document.createElement('form');
                form.method = 'post';
                form.action = `/Admin/Category/Delete/${encodeURIComponent(id)}`;
                const token = document.querySelector('input[name="__RequestVerificationToken"]')?.value;
                if (token) {
                    const tokenInput = document.createElement('input');
                    tokenInput.type = 'hidden';
                    tokenInput.name = '__RequestVerificationToken';
                    tokenInput.value = token;
                    form.appendChild(tokenInput);
                }
                document.body.appendChild(form);
                form.submit();
            }, 200);
        });

        modal.querySelector('#cancelDelete').addEventListener('click', () => {
            modal.classList.add('opacity-0');
            modal.querySelector('div').classList.add('scale-95');
            setTimeout(() => {
                document.body.removeChild(modal);
            }, 200);
        });
    }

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

    let currentPage = 1;
    let rowsPerPageValue = 10;
    let allCategories = [];
    let filteredCategories = [];
    let sortColumn = null;
    let sortDirection = 1;
    let expandedCategories = new Set();

    function init() {
        console.log('Initializing table...');
        updateAllCategories();
        filteredCategories = [...allCategories];
        setupEventListeners();
        updateTable();
    }

    function updateAllCategories() {
        allCategories = Array.from(tableBody?.querySelectorAll('tr') || []);
        console.log('Total categories loaded:', allCategories.length);
    }

    function setupEventListeners() {
        if (searchInput) searchInput.addEventListener('input', handleSearch);
        if (rowsPerPage) rowsPerPage.addEventListener('change', handleRowsPerPageChange);
        if (prevPage) prevPage.addEventListener('click', () => changePage(-1));
        if (nextPage) nextPage.addEventListener('click', () => changePage(1));
        if (firstPage) firstPage.addEventListener('click', () => goToPage(1));
        if (lastPage) lastPage.addEventListener('click', () => goToPage(Math.ceil(filteredCategories.length / rowsPerPageValue)));
        if (prevPageMobile) prevPageMobile.addEventListener('click', () => changePage(-1));
        if (nextPageMobile) nextPageMobile.addEventListener('click', () => changePage(1));

        // Setup expand/collapse buttons
        if (tableBody) {
            tableBody.addEventListener('click', (e) => {
                const btn = e.target.closest('.expand-collapse-btn');
                if (btn) {
                    const mainId = btn.getAttribute('data-main-id');
                    toggleSubcategories(mainId, btn);
                }
            });
        }
    }

    function toggleSubcategories(mainId, btn) {
        if (!mainId) return;
        const subcategories = tableBody?.querySelectorAll(`tr.subcategory[data-parent-id="${mainId}"]`) || [];
        const isExpanded = expandedCategories.has(mainId);

        console.log(`Toggling subcategories for mainId: ${mainId}, isExpanded: ${isExpanded}`);
        subcategories.forEach(row => {
            row.classList.toggle('hidden', isExpanded);
        });

        btn.classList.toggle('expanded', !isExpanded);
        if (isExpanded) {
            expandedCategories.delete(mainId);
        } else {
            expandedCategories.add(mainId);
        }
    }

    function handleSearch() {
        const searchTerm = searchInput?.value.toLowerCase() || '';
        filteredCategories = [];

        allCategories.forEach(row => {
            const categoryName = row.querySelector('.category-name')?.textContent.toLowerCase() || '';
            const isMainCategory = row.classList.contains('main-category');

            if (categoryName.includes(searchTerm) && isMainCategory) {
                filteredCategories.push(row);
                let nextRow = row.nextElementSibling;
                while (nextRow && nextRow.classList.contains('subcategory')) {
                    filteredCategories.push(nextRow);
                    nextRow = nextRow.nextElementSibling;
                }
            } else if (categoryName.includes(searchTerm) && !isMainCategory) {
                let prevRow = row.previousElementSibling;
                while (prevRow && !prevRow.classList.contains('main-category')) {
                    prevRow = prevRow.previousElementSibling;
                }
                if (prevRow && !filteredCategories.includes(prevRow)) {
                    filteredCategories.push(prevRow);
                    let nextRow = prevRow.nextElementSibling;
                    while (nextRow && nextRow.classList.contains('subcategory')) {
                        filteredCategories.push(nextRow);
                        nextRow = nextRow.nextElementSibling;
                    }
                }
            }
        });

        console.log('Filtered categories:', filteredCategories.length);
        currentPage = 1;
        updateTable();
    }

    function handleRowsPerPageChange() {
        rowsPerPageValue = parseInt(rowsPerPage?.value || 10);
        currentPage = 1;
        updateTable();
    }

    function changePage(delta) {
        const newPage = currentPage + delta;
        const totalPages = Math.ceil(filteredCategories.length / rowsPerPageValue);

        if (newPage > 0 && newPage <= totalPages) {
            currentPage = newPage;
            updateTable();
        }
    }

    function goToPage(page) {
        const totalPages = Math.ceil(filteredCategories.length / rowsPerPageValue);

        if (page > 0 && page <= totalPages) {
            currentPage = page;
            updateTable();
        }
    }

    function sortTable(columnIndex) {
        if (sortColumn === columnIndex) {
            sortDirection *= -1;
        } else {
            sortColumn = columnIndex;
            sortDirection = 1;
        }

        const groupedCategories = [];
        let currentGroup = [];

        allCategories.forEach(row => {
            if (row.classList.contains('main-category')) {
                if (currentGroup.length > 0) {
                    groupedCategories.push(currentGroup);
                }
                currentGroup = [row];
            } else {
                currentGroup.push(row);
            }
        });
        if (currentGroup.length > 0) {
            groupedCategories.push(currentGroup);
        }

        groupedCategories.sort((groupA, groupB) => {
            const aValue = groupA[0].cells[columnIndex].textContent.trim();
            const bValue = groupB[0].cells[columnIndex].textContent.trim();

            if (columnIndex === 0) {
                return (parseInt(aValue) - parseInt(bValue)) * sortDirection;
            }
            return aValue.localeCompare(bValue) * sortDirection;
        });

        filteredCategories = groupedCategories.flat();
        currentPage = 1;
        updateTable();
    }

    function updateTable() {
        const startIndex = (currentPage - 1) * rowsPerPageValue;
        const endIndex = startIndex + rowsPerPageValue;
        const paginatedCategories = filteredCategories.slice(startIndex, endIndex);

        if (tableBody) {
            tableBody.innerHTML = '';
            paginatedCategories.forEach(row => {
                const clonedRow = row.cloneNode(true);
                if (clonedRow.classList.contains('subcategory')) {
                    const parentId = clonedRow.getAttribute('data-parent-id');
                    if (parentId && !expandedCategories.has(parentId)) {
                        clonedRow.classList.add('hidden');
                    }
                }
                tableBody.appendChild(clonedRow);
            });

            // Reapply expand/collapse state
            tableBody.querySelectorAll('.expand-collapse-btn').forEach(btn => {
                const mainId = btn.getAttribute('data-main-id');
                if (mainId && expandedCategories.has(mainId)) {
                    btn.classList.add('expanded');
                    tableBody.querySelectorAll(`tr.subcategory[data-parent-id="${mainId}"]`).forEach(row => {
                        row.classList.remove('hidden');
                    });
                }
            });
        }

        updatePaginationInfo();
        updatePaginationControls();
        updateAllCategories(); // Refresh allCategories to reflect current table state
    }

    function updatePaginationInfo() {
        const startItem = (currentPage - 1) * rowsPerPageValue + 1;
        const endItem = Math.min(currentPage * rowsPerPageValue, filteredCategories.length);

        if (paginationInfo) {
            paginationInfo.innerHTML = `
                Showing <span class="font-medium">${startItem}</span> to <span class="font-medium">${endItem}</span> of
                <span class="font-medium">${filteredCategories.length}</span> results
            `;
        }
    }

    function updatePaginationControls() {
        const totalPages = Math.ceil(filteredCategories.length / rowsPerPageValue);

        if (pageNumbers) {
            pageNumbers.innerHTML = '';

            let startPage = Math.max(1, currentPage - 2);
            let endPage = Math.min(totalPages, currentPage + 2);

            if (currentPage <= 3) {
                endPage = Math.min(5, totalPages);
            }
            if (currentPage >= totalPages - 2) {
                startPage = Math.max(1, totalPages - 4);
            }

            for (let i = startPage; i <= endPage; i++) {
                const pageBtn = document.createElement('button');
                pageBtn.className = `relative inline-flex items-center px-2 sm:px-4 py-1 sm:py-2 border text-xs sm:text-sm font-medium transition-colors duration-200 ${
                    i === currentPage
                        ? 'z-10 bg-primary border-primary text-white'
                        : 'bg-white border-gray-300 text-gray-500 hover:bg-gray-50'
                }`;
                pageBtn.textContent = i;
                pageBtn.addEventListener('click', () => goToPage(i));
                pageNumbers.appendChild(pageBtn);
            }
        }

        if (prevPage) prevPage.disabled = currentPage === 1;
        if (nextPage) nextPage.disabled = currentPage === totalPages;
        if (firstPage) firstPage.disabled = currentPage === 1;
        if (lastPage) lastPage.disabled = currentPage === totalPages;
        if (prevPageMobile) prevPageMobile.disabled = currentPage === 1;
        if (nextPageMobile) nextPageMobile.disabled = currentPage === totalPages;
    }

    document.addEventListener('DOMContentLoaded', init);
