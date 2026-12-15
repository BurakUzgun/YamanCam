// Cari ekstre tabloları (.statement-grid): kolon filtreleri. Sayfada birden çok ekstre
// kartı olabilir (Cari Extre raporunda hesap aralığı); her kart kendi filtresini yönetir.
(function () {
    document.querySelectorAll('.statement-card').forEach(function (card) {
        var grid = card.querySelector('.statement-grid');
        if (!grid) return;

        var filters = grid.querySelectorAll('.column-filter');
        var dataRows = grid.querySelectorAll('tbody tr.data-row');
        var noResultsRow = grid.querySelector('.statement-no-results');
        var clearButton = card.querySelector('.statement-clear-filters');

        function applyFilters() {
            var visibleCount = 0;
            dataRows.forEach(function (row) {
                var visible = true;
                filters.forEach(function (input) {
                    var query = (input.value || '').toLocaleLowerCase('tr-TR').trim();
                    if (!query) return;
                    var cell = row.cells[parseInt(input.getAttribute('data-col'), 10)];
                    var text = (cell ? cell.textContent : '').toLocaleLowerCase('tr-TR');
                    if (text.indexOf(query) === -1) visible = false;
                });
                row.classList.toggle('d-none', !visible);
                if (visible) visibleCount++;
            });
            if (noResultsRow) noResultsRow.classList.toggle('d-none', visibleCount > 0);
        }

        filters.forEach(function (input) { input.addEventListener('input', applyFilters); });
        if (clearButton) {
            clearButton.addEventListener('click', function () {
                filters.forEach(function (input) { input.value = ''; });
                applyFilters();
            });
        }
    });
})();
