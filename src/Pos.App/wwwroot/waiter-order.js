/* Static Razor SSR adapter for the LAN waiter workspace. Mirrors guest-order.js interaction patterns. */
(function () {
    'use strict';
    var token = sessionStorage.waiterToken || '', state = null, cart = [], pending = null, activeItem = null, category = '', dirty = false, overviewSignature = '', polling = false;
    var pairCode = new URLSearchParams(location.search).get('pair') || '';
    function $(id) { return document.getElementById(id); }
    function all(selector, root) { return Array.prototype.slice.call((root || document).querySelectorAll(selector)); }
    function esc(value) { return String(value == null ? '' : value).replace(/[&<>"']/g, function (c) { return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]; }); }
    function money(value) { return Number(value || 0).toLocaleString('vi-VN') + ' ₫'; }
    function uuid() { return (window.crypto && crypto.randomUUID) ? crypto.randomUUID() : 'web-' + Date.now() + '-' + Math.random().toString(36).slice(2); }
    function fieldError(node, message, control) { node.textContent = message; node.hidden = !message; if (control) control.setAttribute('aria-invalid', message ? 'true' : 'false'); }
    function changed() { dirty = true; pending = null; $('status').textContent = ''; }
    function showPair(message, error) {
        $('pair').hidden = false; $('pair').classList.remove('hidden'); $('workspace').hidden = true; $('workspace').classList.add('hidden');
        $('pair-error').textContent = message || (pairCode ? 'QR đã sẵn sàng. Bấm Ghép thiết bị này để bắt đầu.' : 'Cần quét QR ghép nối từ máy POS.');
        $('pair-error').hidden = false; $('pair-error').className = error ? 'text-xs text-destructive' : 'text-xs text-muted-foreground';
    }
    function showWorkspace() { $('pair').hidden = true; $('pair').classList.add('hidden'); $('workspace').hidden = false; $('workspace').classList.remove('hidden'); }
    function net(ok, text) { $('network').className = ok ? 'text-xs text-emerald-700' : 'rounded-md bg-destructive px-3 py-2 text-xs text-destructive-foreground'; $('network').textContent = text || (ok ? 'Đã kết nối POS' : 'Mất kết nối · thao tác chưa được xác nhận'); }
    function api(url, method, body) {
        var headers = {}; if (token) headers.Authorization = 'Bearer ' + token; if (body) headers['Content-Type'] = 'application/json';
        return fetch(url, { method: method || 'GET', headers: headers, body: body ? JSON.stringify(body) : undefined }).then(function (r) {
            return r.json().catch(function () { return {}; }).then(function (b) {
                if (r.status === 401) { sessionStorage.removeItem('waiterToken'); token = ''; showPair('Thiết bị đã bị thu hồi hoặc tài khoản không còn quyền. Quét QR mới để ghép lại.', true); }
                if (!r.ok) { var e = new Error(b.error || 'Không thể xử lý.'); e.status = r.status; throw e; }
                net(true); return b;
            });
        }).catch(function (e) { if (!e.status) net(false); throw e; });
    }

    $('pairButton').addEventListener('click', function () {
        var name = $('device').value.trim() || 'Điện thoại phục vụ';
        if (!pairCode) { showPair('Thiếu QR ghép nối. Mở Thiết bị phục vụ LAN trên POS và quét QR mới.', true); return; }
        api('/api/waiter/pair-qr', 'POST', { code: pairCode, deviceName: name }).then(function (b) {
            token = b.token; sessionStorage.waiterToken = token; history.replaceState(null, '', '/waiter'); return load();
        }).catch(function (e) { showPair(e.message, true); });
    });
    $('logout').addEventListener('click', function () { sessionStorage.clear(); token = ''; showPair('Đã đăng xuất thiết bị. Quét QR mới nếu cần dùng lại.', false); });

    function combo(id) {
        var trigger = $(id), box = trigger.closest('[data-slot="combobox"]'), panel = box && box.querySelector('[data-slot="combobox-content"]');
        return { trigger: trigger, box: box, panel: panel, value: box && box.querySelector('[data-combobox-value]'), label: box && box.querySelector('[data-slot="combobox-value"]') };
    }
    function closeCombo(c) { if (!c.panel) return; c.panel.hidden = true; c.trigger.setAttribute('aria-expanded', 'false'); }
    function fillCombo(id, items, selected, onSelect) {
        var c = combo(id); if (!c.panel) return;
        var list = c.panel.querySelector('[data-slot="combobox-list"]') || c.panel;
        list.innerHTML = items.map(function (item) { return '<button type="button" role="option" data-slot="combobox-item" data-value="' + esc(item.value) + '" class="w-full rounded-sm px-2 py-1.5 text-left text-sm hover:bg-accent" aria-selected="' + (item.value === selected ? 'true' : 'false') + '">' + esc(item.label) + '</button>'; }).join('');
        c.panel.removeAttribute('popover'); closeCombo(c); c.value.value = selected || '';
        var current = items.filter(function (x) { return x.value === selected; })[0]; c.label.textContent = current ? current.label : c.trigger.getAttribute('data-placeholder') || (id === 'table' ? 'Chọn bàn' : 'Tất cả danh mục');
        all('[data-slot="combobox-item"]', list).forEach(function (item) { item.addEventListener('click', function () { closeCombo(c); onSelect(item.getAttribute('data-value')); }); });
        if (!c.trigger.hasAttribute('data-waiter-bound')) {
            c.trigger.setAttribute('data-waiter-bound', '');
            c.trigger.addEventListener('click', function () {
                if (!c.panel.hidden) { closeCombo(c); return; }
                var rect = c.trigger.getBoundingClientRect(); c.panel.hidden = false; c.panel.style.position = 'fixed'; c.panel.style.margin = '0';
                c.panel.style.top = Math.min(rect.bottom + 4, window.innerHeight - 180) + 'px'; c.panel.style.left = Math.max(8, Math.min(rect.left, window.innerWidth - rect.width - 8)) + 'px';
                c.panel.style.width = rect.width + 'px'; c.panel.style.maxHeight = 'min(20rem, 60vh)'; c.panel.style.overflowY = 'auto'; c.trigger.setAttribute('aria-expanded', 'true');
            });
            document.addEventListener('click', function (event) { if (!c.box.contains(event.target)) closeCombo(c); });
        }
    }
    function selectedTableId() { var c = combo('table'); return c.value ? c.value.value : ''; }

    function load(tableId, background) {
        return api('/api/waiter/overview' + (tableId ? '?tableId=' + encodeURIComponent(tableId) : '')).then(function (overview) {
            var signature = JSON.stringify(overview);
            if (background && signature === overviewSignature) return;
            overviewSignature = signature; state = overview; dirty = false; showWorkspace(); $('employee').textContent = overview.employeeName;
            if (!tableId && overview.tables[0]) return load(overview.tables[0].id, background);
            var tables = overview.tables.map(function (t) { return { value: t.id, label: t.areaName + ' · ' + t.name + ' · ' + t.status }; });
            fillCombo('table', tables, tableId || '', function (value) { changed(); load(value); });
            var categories = [{ value: '', label: 'Tất cả danh mục' }];
            overview.menu.forEach(function (item) { if (!categories.some(function (x) { return x.value === item.category; })) categories.push({ value: item.category, label: item.category }); });
            function selectCategory(value) { category = value; fillCombo('sales-category-filter', categories, category, selectCategory); filterProducts(); }
            fillCombo('sales-category-filter', categories, category, selectCategory);
            var selected = overview.tables.filter(function (x) { return x.id === tableId; })[0];
            cart = (selected && selected.lines || []).map(function (line) { return lineFromInput(line); });
            render(selected); renderMenu(); renderCart();
        }).catch(function (e) { if (!token) showPair(e.message, true); else $('status').textContent = e.message; });
    }
    function lineFromInput(line) {
        var item = state.menu.filter(function (x) { return x.id === line.productId; })[0];
        var labels = [], price = item ? item.displayPrice : 0;
        if (item) item.options.forEach(function (group) { group.values.forEach(function (value) { if ((line.optionValueIds || []).indexOf(value.id) >= 0) { labels.push(value.label); price += value.priceAdjustment; } }); });
        return { productId: line.productId, name: item ? item.name : 'Món', quantity: line.quantity, optionValueIds: line.optionValueIds || [], labels: labels, note: line.note || '', price: price };
    }
    function render(selected) {
        $('selected-table').textContent = selected ? selected.areaName + ' · ' + selected.name : 'Chọn bàn';
        $('bill').textContent = selected && selected.orderCode ? selected.orderCode : 'Chưa có bill mở';
    }
    function renderMenu() {
        $('menu').innerHTML = '';
        state.menu.forEach(function (item, index) {
            var tile = $('product-template').content.firstElementChild.cloneNode(true);
            tile.setAttribute('data-product', String(index)); tile.querySelector('h3').textContent = item.name; tile.querySelector('h3').title = item.name;
            tile.querySelector('[data-category-label]').textContent = item.category; var prices = all('p', tile); prices[prices.length - 1].textContent = money(item.displayPrice);
            tile.addEventListener('click', function () { openProduct(index, tile); }); $('menu').appendChild(tile);
        });
        filterProducts();
    }
    function filterProducts() {
        var search = $('sales-product-search').value.toLocaleLowerCase(), visible = 0;
        all('#menu [data-product]').forEach(function (tile) { var item = state.menu[Number(tile.getAttribute('data-product'))]; tile.hidden = (category && item.category !== category) || item.name.toLocaleLowerCase().indexOf(search) < 0; if (!tile.hidden) visible++; });
        $('no-products').hidden = visible > 0;
    }
    $('sales-product-search').addEventListener('input', filterProducts);

    var dialog = $('waiter-product'), dialogOpener = null;
    function closeDialog() { dialog.close(); if (dialogOpener) dialogOpener.focus(); }
    all('[data-slot="dialog-close"]', dialog).forEach(function (button) { button.addEventListener('click', closeDialog); });
    function openProduct(index, opener) {
        if (pending) return; activeItem = state.menu[index]; dialogOpener = opener;
        var existing = cart.filter(function (x) { return x.productId === activeItem.id; })[0];
        dialog.querySelector('[data-dialog-name]').textContent = activeItem.name; dialog.querySelector('[data-dialog-price]').textContent = money(activeItem.displayPrice);
        dialog.querySelector('[data-quantity]').value = existing ? existing.quantity : 1; dialog.querySelector('[data-note]').value = existing ? existing.note : '';
        fieldError(dialog.querySelector('[data-quantity-error]'), '', dialog.querySelector('[data-quantity]'));
        var host = dialog.querySelector('[data-options]'); host.innerHTML = '';
        activeItem.options.forEach(function (group, groupIndex) {
            var card = $('option-group-template').content.firstElementChild.cloneNode(true); card.setAttribute('data-option-group', String(groupIndex));
            card.querySelector('[data-option-label]').textContent = group.groupLabel; card.querySelector('[data-option-range]').textContent = 'Chọn ' + group.minimum + '–' + group.maximum;
            group.values.forEach(function (value) {
                var button = $('option-value-template').content.firstElementChild.cloneNode(true), selected = !!existing && existing.optionValueIds.indexOf(value.id) >= 0;
                button.setAttribute('data-option-value', value.id); button.setAttribute('aria-pressed', selected ? 'true' : 'false'); button.className = button.getAttribute(selected ? 'data-on-class' : 'data-off-class');
                button.textContent = value.label + (value.priceAdjustment ? ' ' + (value.priceAdjustment > 0 ? '+' : '') + money(value.priceAdjustment) : '');
                button.addEventListener('click', function () {
                    var next = button.getAttribute('aria-pressed') !== 'true'; all('[data-option-value]', card).forEach(function (x) { if (group.maximum === 1 && next) setOption(x, false); }); setOption(button, next);
                }); card.querySelector('[data-option-values]').appendChild(button);
            }); host.appendChild(card);
        });
        dialog.showModal();
    }
    function setOption(button, selected) { button.setAttribute('aria-pressed', selected ? 'true' : 'false'); button.className = button.getAttribute(selected ? 'data-on-class' : 'data-off-class'); }
    all('[data-quantity-decrease], [data-quantity-increase]', dialog).forEach(function (button) {
        button.addEventListener('click', function () { var input = dialog.querySelector('[data-quantity]'), value = Number(input.value) || 1; value += button.hasAttribute('data-quantity-increase') ? 1 : -1; input.value = String(Math.max(1, Math.min(99, value))); fieldError(dialog.querySelector('[data-quantity-error]'), '', input); });
    });
    dialog.querySelector('[data-add]').addEventListener('click', function () {
        if (!activeItem || pending) return;
        var quantityControl = dialog.querySelector('[data-quantity]'), quantity = Number(quantityControl.value), valid = Number.isInteger(quantity) && quantity >= 1 && quantity <= 99;
        fieldError(dialog.querySelector('[data-quantity-error]'), valid ? '' : 'Số lượng phải từ 1 đến 99.', quantityControl);
        var values = [], labels = [], price = activeItem.displayPrice;
        all('[data-option-group]', dialog).forEach(function (card) {
            var group = activeItem.options[Number(card.getAttribute('data-option-group'))], chosen = all('[data-option-value][aria-pressed="true"]', card), ok = chosen.length >= group.minimum && chosen.length <= group.maximum;
            fieldError(card.querySelector('[data-option-error]'), ok ? '' : 'Vui lòng chọn từ ' + group.minimum + ' đến ' + group.maximum + ' lựa chọn.'); valid = valid && ok;
            chosen.forEach(function (button) { var id = button.getAttribute('data-option-value'); values.push(id); group.values.forEach(function (value) { if (value.id === id) { labels.push(value.label); price += value.priceAdjustment; } }); });
        });
        if (!valid) return;
        cart = cart.filter(function (x) { return x.productId !== activeItem.id; }); cart.push({ productId: activeItem.id, name: activeItem.name, quantity: quantity, optionValueIds: values, labels: labels, note: dialog.querySelector('[data-note]').value.trim(), price: price });
        changed(); renderCart(); closeDialog();
    });
    function renderCart() {
        all('[data-cart-row]').forEach(function (row) { row.remove(); }); $('empty-cart').hidden = cart.length > 0;
        cart.forEach(function (line, index) {
            var row = $('cart-row-template').content.firstElementChild.cloneNode(true); row.setAttribute('data-cart-row', ''); row.querySelector('[data-line-name]').textContent = line.name;
            row.querySelector('[data-line-note]').textContent = line.labels.concat(line.note ? [line.note] : []).join(' · ') || 'Không ghi chú'; row.querySelector('[data-line-quantity]').textContent = '× ' + line.quantity; row.querySelector('[data-line-total]').textContent = money(line.price * line.quantity);
            row.querySelector('[data-remove]').addEventListener('click', function () { if (!pending) { cart.splice(index, 1); changed(); renderCart(); } }); $('cart').appendChild(row);
        });
        var count = cart.reduce(function (sum, line) { return sum + line.quantity; }, 0);
        var subtotal = cart.reduce(function (sum, line) { return sum + line.price * line.quantity; }, 0);
        var selected = state && state.tables.filter(function (x) { return x.id === selectedTableId(); })[0];
        $('item-count').textContent = count + ' món';
        $('bill-total').textContent = dirty || !selected || !selected.billId ? 'Tạm tính ' + money(subtotal) : money(selected.total);
    }
    function resetAfterSave(result) {
        dirty = false; cart = []; overviewSignature = ''; category = '';
        fillCombo('table', state.tables.map(function (t) { return { value: t.id, label: t.areaName + ' · ' + t.name + ' · ' + t.status }; }), '', function (value) { changed(); load(value); });
        fillCombo('sales-category-filter', [{ value: '', label: 'Tất cả danh mục' }], '', function () {});
        state.menu = []; render(null); renderMenu(); renderCart();
        $('status').className = 'min-h-5 text-xs text-emerald-700';
        $('status').textContent = 'Đã lưu ' + result.orderCode + '. Chọn bàn tiếp theo.';
    }
    $('save').addEventListener('click', function () {
        var table = state.tables.filter(function (x) { return x.id === selectedTableId(); })[0];
        if (!table) { $('status').textContent = 'Vui lòng chọn bàn.'; return; } if (!cart.length) { $('status').textContent = 'Bill phải có ít nhất một món.'; return; }
        if (!pending || pending.tableId !== table.id) pending = { idempotencyKey: uuid(), tableId: table.id, billId: table.billId, expectedRevision: table.revision || 0, lines: cart.map(function (x) { return { productId: x.productId, quantity: x.quantity, optionValueIds: x.optionValueIds, note: x.note }; }), sendToKitchen: false };
        $('status').textContent = 'Đang lưu…';
        api('/api/waiter/bill', 'PUT', pending).then(function (result) { pending = null; resetAfterSave(result); }).catch(function (e) { $('status').className = 'min-h-5 text-xs text-destructive'; $('status').textContent = e.status === 409 ? e.message + ' Đã tải lại dữ liệu; hãy kiểm tra rồi gửi lại.' : e.message; if (e.status === 409) { pending = null; load(table.id); } });
    });
    window.addEventListener('online', function () { net(true); }); window.addEventListener('offline', function () { net(false); });
    window.setInterval(function () {
        if (!token || !state || !selectedTableId() || dirty || pending || polling || dialog.open || document.hidden) return;
        polling = true; load(selectedTableId(), true).finally(function () { polling = false; });
    }, 2000);
    if (token) load(); else showPair();
}());
