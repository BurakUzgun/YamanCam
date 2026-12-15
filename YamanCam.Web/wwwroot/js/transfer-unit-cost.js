/*
 * Transfer fişlerinde (Şubeler Arası Transfer, Farklı Ürün Transfer) birim fiyatı,
 * çıkan şubenin fiş tarihindeki yürüyen ortalama maliyetiyle otomatik doldurur
 * (eski sistemde stok seçilince çıkan şubedeki son MNetMaliyet yazılıyordu).
 * Fiyat elle değiştirilebilir; çıkan şube ya da tarih değişince dolu satırlar yeniden doldurulur.
 * Satırdaki adet, çıkan şubedeki bakiyeyi aşarsa adet kutusu uyarı rengi alır.
 */
(function () {
    function init(options) {
        var linesBody = document.getElementById(options.linesBodyId || 'linesBody');
        var outWorkPlace = document.getElementById(options.outWorkPlaceId || 'OutWorkPlaceId');
        var dateInput = document.getElementById(options.dateId || 'VoucherDate');
        if (!linesBody || !outWorkPlace) return null;

        function fmt(value, decimals) {
            return Number(value || 0).toLocaleString('tr-TR', { minimumFractionDigits: decimals, maximumFractionDigits: decimals });
        }

        function checkBalance(row) {
            var qtyInput = row.querySelector('.line-qty');
            if (!qtyInput) return;
            var balance = row.dataset.outBalance;
            if (balance === undefined || balance === '') {
                qtyInput.classList.remove('is-invalid');
                qtyInput.title = '';
                return;
            }
            var qty = parseFloat(qtyInput.value) || 0;
            var over = qty > parseFloat(balance);
            qtyInput.classList.toggle('is-invalid', over);
            qtyInput.title = over ? 'Çıkan şubedeki bakiye: ' + fmt(balance, options.qtyDec) : '';
        }

        function fillRow(row) {
            var stockSelect = row.querySelector(options.stockSelector);
            var stockId = stockSelect ? stockSelect.value : '';
            var outId = outWorkPlace.value;
            var priceInput = row.querySelector('.line-price');

            if (!stockId || stockId === '0' || !outId || !priceInput) {
                delete row.dataset.outBalance;
                checkBalance(row);
                return;
            }

            var params = new URLSearchParams({
                stockId: stockId,
                outWorkPlaceId: outId,
                date: dateInput ? dateInput.value : '',
                transferId: options.transferId || 0
            });

            fetch(options.url + '?' + params.toString(), { headers: { 'Accept': 'application/json' } })
                .then(function (r) { return r.ok ? r.json() : null; })
                .then(function (data) {
                    if (!data) return;
                    /* Yanıt gelene kadar stok değiştiyse eski yanıtı yok say. */
                    if (stockSelect.value !== stockId || outWorkPlace.value !== outId) return;

                    priceInput.value = Number(data.unitCost || 0).toFixed(options.priceDec);
                    priceInput.title = 'Çıkan şube ortalama maliyeti. Bakiye: ' + fmt(data.quantity, options.qtyDec);
                    row.dataset.outBalance = data.quantity;
                    checkBalance(row);
                    if (options.onChanged) options.onChanged(row);
                })
                .catch(function () { /* maliyet alınamazsa fiyat elle girilir */ });
        }

        function fillAll() {
            linesBody.querySelectorAll('tr.line-row').forEach(fillRow);
        }

        function bindRow(row) {
            var stockSelect = row.querySelector(options.stockSelector);
            if (stockSelect) {
                stockSelect.addEventListener('change', function () { fillRow(row); });
            }
            var qtyInput = row.querySelector('.line-qty');
            if (qtyInput) {
                qtyInput.addEventListener('input', function () { checkBalance(row); });
            }
        }

        linesBody.querySelectorAll('tr.line-row').forEach(bindRow);
        outWorkPlace.addEventListener('change', fillAll);
        if (dateInput) dateInput.addEventListener('change', fillAll);

        return { bindRow: bindRow, fillRow: fillRow, fillAll: fillAll };
    }

    window.TransferUnitCost = { init: init };
})();
