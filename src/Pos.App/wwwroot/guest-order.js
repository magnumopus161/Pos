/* Static Razor SSR adapter: no eval, Unpoly navigation, Blazor circuit or POS session. */
(function () {
    'use strict';
    var menu = JSON.parse(document.getElementById('guest-data').textContent);
    var cart = [], pending = null, sending = false, table = '', category = '';
    var status = document.getElementById('guest-status');
    var send = document.getElementById('send');
    function all(selector, root) { return Array.prototype.slice.call((root || document).querySelectorAll(selector)); }
    function money(value) { return Number(value).toLocaleString('vi-VN') + ' ₫'; }
    function error(node, message, control) {
        node.textContent = message; node.hidden = !message;
        if (control) control.setAttribute('aria-invalid', message ? 'true' : 'false');
    }
    function changed() { pending = null; status.textContent = ''; }
    function filter() {
        var search = document.getElementById('sales-product-search').value.toLocaleLowerCase();
        var visible = 0;
        all('[data-product]').forEach(function (tile) {
            var item = menu.items[Number(tile.getAttribute('data-product'))];
            tile.hidden = (category && item.category !== category) || item.name.toLocaleLowerCase().indexOf(search) < 0;
            if (!tile.hidden) visible++;
        });
        document.getElementById('no-products').hidden = visible > 0;
    }
    document.getElementById('sales-product-search').addEventListener('input', filter);
    // The same PosCombobox markup as the Hybrid app, with a local, CSP-safe SSR controller.
    all('[data-slot="combobox"]').forEach(function (box) {
        var trigger = box.querySelector('[data-slot="combobox-trigger"]');
        var panel = box.querySelector('[data-slot="combobox-content"]');
        var search = panel.querySelector('input');
        panel.removeAttribute('popover'); panel.hidden = true;
        trigger.setAttribute('aria-expanded', 'false');
        function close() { panel.hidden = true; trigger.setAttribute('aria-expanded', 'false'); }
        trigger.addEventListener('click', function () {
            if (!panel.hidden) { close(); return; }
            var rect = trigger.getBoundingClientRect();
            panel.hidden = false;
            panel.style.position = 'fixed'; panel.style.margin = '0';
            panel.style.top = Math.min(rect.bottom + 4, window.innerHeight - 180) + 'px';
            panel.style.left = Math.max(8, Math.min(rect.left, window.innerWidth - rect.width - 8)) + 'px';
            panel.style.width = rect.width + 'px'; panel.style.minWidth = '0';
            panel.style.maxHeight = 'min(20rem, 60vh)'; panel.style.overflowY = 'auto';
            trigger.setAttribute('aria-expanded', 'true'); search.focus();
        });
        search.addEventListener('input', function () {
            all('[data-slot="combobox-item"]', panel).forEach(function (item) {
                item.hidden = item.textContent.toLocaleLowerCase().indexOf(search.value.toLocaleLowerCase()) < 0;
            });
        });
        all('[data-slot="combobox-item"]', panel).forEach(function (item) {
            item.addEventListener('click', function () {
                if (trigger.id === 'guest-table' && pending) { close(); return; }
                var value = item.getAttribute('data-value');
                box.querySelector('[data-combobox-value]').value = value;
                box.querySelector('[data-slot="combobox-value"]').textContent = item.textContent.trim();
                all('[data-slot="combobox-item"]', panel).forEach(function (x) { x.setAttribute('aria-selected', x === item ? 'true' : 'false'); });
                if (trigger.id === 'guest-table') {
                    table = value; changed(); document.getElementById('selected-table').textContent = item.textContent.trim();
                    error(document.getElementById('table-error'), '', trigger);
                } else { category = value; filter(); }
                close(); trigger.focus();
            });
        });
        box.addEventListener('keydown', function (event) {
            if (event.key === 'Escape') { close(); trigger.focus(); }
            if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
                var items = all('[data-slot="combobox-item"]', panel).filter(function (x) { return !x.hidden; });
                if (!panel.hidden && items.length) {
                    event.preventDefault();
                    var index = items.indexOf(document.activeElement) + (event.key === 'ArrowDown' ? 1 : -1);
                    items[(index + items.length) % items.length].focus();
                }
            }
        });
        document.addEventListener('click', function (event) { if (!box.contains(event.target)) close(); });
    });
    function renderCart() {
        all('[data-cart-row]').forEach(function (row) { row.remove(); });
        document.getElementById('empty-cart').hidden = cart.length > 0;
        cart.forEach(function (line, index) {
            var row = document.getElementById('cart-line-template').content.firstElementChild.cloneNode(true);
            row.setAttribute('data-cart-row', '');
            row.querySelector('[data-line-name]').textContent = line.name;
            row.querySelector('[data-line-note]').textContent = line.labels.concat(line.note ? [line.note] : []).join(' · ');
            row.querySelector('[data-line-quantity]').textContent = '× ' + line.quantity;
            row.querySelector('[data-line-total]').textContent = money(line.price * line.quantity);
            row.querySelector('[data-remove]').addEventListener('click', function () { if (!pending) { cart.splice(index, 1); changed(); renderCart(); } });
            document.getElementById('guest-cart').appendChild(row);
        });
    }
    var fallback = null;
    function closeDialog(dialog) {
        if (fallback && fallback.dialog === dialog) {
            dialog.removeAttribute('open'); dialog.removeAttribute('aria-modal');
            dialog.style.cssText = fallback.styles;
            fallback.siblings.forEach(function (entry) { entry.node.hidden = entry.hidden; });
            var opener = fallback.opener; fallback = null; opener.focus();
        } else dialog.close();
    }
    document.addEventListener('keydown', function (event) {
        if (!fallback) return;
        if (event.key === 'Escape') { event.preventDefault(); closeDialog(fallback.dialog); return; }
        if (event.key === 'Tab') {
            var controls = all('button:not(:disabled), input:not(:disabled), textarea:not(:disabled), [tabindex="0"]', fallback.dialog);
            var first = controls[0], last = controls[controls.length - 1];
            if (event.shiftKey && document.activeElement === first) { event.preventDefault(); last.focus(); }
            else if (!event.shiftKey && document.activeElement === last) { event.preventDefault(); first.focus(); }
        }
    });
    all('[data-product]').forEach(function (tile) {
        tile.addEventListener('click', function () {
            if (pending) return;
            var dialog = document.getElementById(tile.getAttribute('data-target'));
            var quantity = dialog.querySelector('[data-quantity]');
            if (quantity) { quantity.value = '1'; quantity.setAttribute('aria-invalid', 'false'); }
            var note = dialog.querySelector('[data-note]');
            if (note) note.value = '';
            all('[data-option-value]', dialog).forEach(function (x) { x.setAttribute('aria-pressed', 'false'); x.className = x.getAttribute('data-off-class'); x.setAttribute('aria-invalid', 'false'); });
            all('[data-option-error], [data-quantity-error]', dialog).forEach(function (x) { x.textContent = ''; x.hidden = true; });
            if (typeof dialog.showModal !== 'function') {
                var siblings = all('body > *').filter(function (x) { return x !== dialog && !/^(SCRIPT|TEMPLATE)$/.test(x.tagName); })
                    .map(function (x) { var entry = { node: x, hidden: x.hidden }; x.hidden = true; return entry; });
                fallback = { dialog: dialog, opener: tile, siblings: siblings, styles: dialog.style.cssText };
                dialog.setAttribute('open', ''); dialog.setAttribute('aria-modal', 'true');
                dialog.style.cssText += ';display:grid;position:fixed;top:1rem;left:1rem;margin:0;width:calc(100vw - 2rem);max-height:calc(100vh - 2rem);';
                dialog.querySelector('button, input, textarea').focus(); return;
            }
            dialog.showModal();
        });
    });
    all('[data-slot="dialog-close"]').forEach(function (button) { button.addEventListener('click', function () { closeDialog(button.closest('dialog')); }); });
    all('[data-option-group]').forEach(function (group) {
        group.addEventListener('click', function (event) {
            var config = group.closest('[data-configurator]');
            var option = menu.items[Number(config.getAttribute('data-configurator'))].options[Number(group.getAttribute('data-option-group'))];
            var button = event.target.closest('[data-option-value]');
            if (!button) return;
            var selected = button.getAttribute('aria-pressed') !== 'true';
            all('[data-option-value]', group).forEach(function (x) {
                var active = x === button ? selected : option.maximum === 1 && selected ? false : x.getAttribute('aria-pressed') === 'true';
                x.setAttribute('aria-pressed', active ? 'true' : 'false');
                x.className = x.getAttribute(active ? 'data-on-class' : 'data-off-class');
            });
        });
    });
    all('[data-quantity-decrease], [data-quantity-increase]').forEach(function (button) {
        button.addEventListener('click', function () {
            var input = button.parentNode.querySelector('[data-quantity]');
            var value = Number(input.value) || 1;
            value += button.hasAttribute('data-quantity-increase') ? 1 : -1;
            input.value = String(Math.max(1, Math.min(99, value)));
            error(button.closest('[data-slot="field"]').querySelector('[data-quantity-error]'), '', input);
        });
    });
    all('[data-add]').forEach(function (button) {
        button.addEventListener('click', function () {
            if (pending) return;
            var item = menu.items[Number(button.getAttribute('data-add'))], dialog = button.closest('dialog');
            var quantityControl = dialog.querySelector('[data-quantity]'), quantity = Number(quantityControl.value);
            var valid = Number.isInteger(quantity) && quantity >= 1 && quantity <= 99;
            error(dialog.querySelector('[data-quantity-error]'), valid ? '' : 'Số lượng phải từ 1 đến 99.', quantityControl);
            var values = [], labels = [], price = item.displayPrice;
            all('[data-option-group]', dialog).forEach(function (group) {
                var option = item.options[Number(group.getAttribute('data-option-group'))];
                var chosen = all('[data-option-value][aria-pressed="true"]', group), ok = chosen.length >= option.minimum && chosen.length <= option.maximum;
                error(group.querySelector('[data-option-error]'), ok ? '' : 'Vui lòng chọn từ ' + option.minimum + ' đến ' + option.maximum + ' lựa chọn.');
                all('[data-option-value]', group).forEach(function (x) { x.setAttribute('aria-invalid', ok ? 'false' : 'true'); });
                valid = valid && ok;
                chosen.forEach(function (input) {
                    var valueId = input.getAttribute('data-option-value');
                    values.push(valueId);
                    option.values.forEach(function (v) { if (v.id === valueId) { labels.push(v.label); price += v.priceAdjustment; } });
                });
            });
            if (!valid) return;
            cart.push({ productId: item.id, name: item.name, quantity: quantity, optionValueIds: values, labels: labels, note: dialog.querySelector('[data-note]').value.trim(), price: price });
            changed(); renderCart(); closeDialog(dialog);
        });
    });
    send.addEventListener('click', function () {
        if (sending) return;
        error(document.getElementById('table-error'), table ? '' : 'Vui lòng chọn bàn trước khi gửi món.', document.getElementById('guest-table'));
        if (!table) return;
        if (!cart.length) { status.textContent = 'Vui lòng chọn ít nhất một món.'; return; }
        if (!pending) pending = { idempotencyKey: 'web-' + Date.now() + '-' + Math.random().toString(36).slice(2), tableId: table, lines: cart.map(function (x) { return { productId: x.productId, quantity: x.quantity, optionValueIds: x.optionValueIds, note: x.note }; }) };
        sending = true; send.disabled = true; status.textContent = 'Đang gửi yêu cầu…';
        var xhr = new XMLHttpRequest();
        xhr.open('POST', '/api/self-order/' + encodeURIComponent(location.pathname.split('/').pop()) + '/requests');
        xhr.setRequestHeader('Content-Type', 'application/json'); xhr.timeout = 20000;
        function fail() { sending = false; send.disabled = false; status.textContent = 'Chưa xác nhận được kết quả. Giữ nguyên giỏ và bấm Gửi yêu cầu để thử lại an toàn.'; }
        xhr.onerror = fail; xhr.ontimeout = fail;
        xhr.onload = function () {
            sending = false; send.disabled = false;
            var result;
            try { result = JSON.parse(xhr.responseText); } catch (e) { fail(); return; }
            if (xhr.status < 200 || xhr.status >= 300) {
                if (xhr.status >= 400 && xhr.status < 500) pending = null;
                status.textContent = result.error || 'Không gửi được yêu cầu. Bấm Gửi yêu cầu để thử lại.'; return;
            }
            status.textContent = 'Đã gửi ' + result.orderCode + ' · ' + money(result.total) + '. Không cần gửi lại; vui lòng chờ nhân viên xác nhận và phục vụ tại bàn.';
            cart = []; pending = null; renderCart();
        };
        xhr.send(JSON.stringify(pending));
    });
}());
