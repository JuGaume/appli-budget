// Sortable tables: any <table class="bf-sortable"> with a <thead>.
// Each header with text becomes a button; clicking sorts the <tbody> rows (the <tfoot> stays put),
// a second click reverses the order. The last sort of each table is remembered in this browser
// (localStorage, per page path and table, by column title) and re-applied on the next visit. Sort key of a cell: its data-sort attribute, else the value of an
// input/select inside it, else its text. Amounts like "1 167,32 €" or "-250,50 € *" sort as numbers;
// empty cells and "—" always go last.
(function () {
    "use strict";

    function sortKey(cell) {
        if (!cell) return "";
        if (cell.dataset.sort !== undefined) return cell.dataset.sort;
        var field = cell.querySelector("input:not([type=hidden]), select");
        if (field) {
            if (field.tagName === "SELECT") return field.options[field.selectedIndex] ? field.options[field.selectedIndex].text : "";
            return field.value;
        }
        return cell.textContent;
    }

    function asNumber(text) {
        var t = text.replace(/[\s  €*]/g, "").replace(",", ".");
        return /^[-+]?\d+(\.\d+)?$/.test(t) ? parseFloat(t) : null;
    }

    function isBlank(text) {
        var t = text.trim();
        return t === "" || t === "—" || t === "?";
    }

    var collator = new Intl.Collator("fr", { sensitivity: "base", numeric: true });

    function compare(a, b) {
        var ba = isBlank(a), bb = isBlank(b);
        if (ba || bb) return ba === bb ? 0 : (ba ? 1 : -1);
        var na = asNumber(a), nb = asNumber(b);
        if (na !== null && nb !== null) return na - nb;
        return collator.compare(a.trim(), b.trim());
    }

    function storageKey(table) {
        var tables = Array.prototype.indexOf.call(document.querySelectorAll("table.bf-sortable"), table);
        return "bf-sort:" + location.pathname.toLowerCase() + ":" + tables;
    }

    function remember(table, label, ascending) {
        try { localStorage.setItem(storageKey(table), JSON.stringify({ col: label, asc: ascending })); } catch (e) { /* storage unavailable */ }
    }

    function recall(table) {
        try { return JSON.parse(localStorage.getItem(storageKey(table)) || "null"); } catch (e) { return null; }
    }

    function sortBy(table, th, index, ascending) {
        var tbody = table.tBodies[0];
        if (!tbody) return;
        table.querySelectorAll("thead th[aria-sort]").forEach(function (h) { h.removeAttribute("aria-sort"); });
        th.setAttribute("aria-sort", ascending ? "ascending" : "descending");

        var rows = Array.prototype.slice.call(tbody.rows).map(function (row, i) { return { row: row, i: i }; });
        rows.sort(function (x, y) {
            var ka = sortKey(x.row.cells[index]), kb = sortKey(y.row.cells[index]);
            var blankA = isBlank(ka), blankB = isBlank(kb);
            if (blankA || blankB) return blankA === blankB ? x.i - y.i : (blankA ? 1 : -1);
            var c = compare(ka, kb);
            if (!ascending) c = -c;
            return c !== 0 ? c : x.i - y.i;
        });
        rows.forEach(function (r) { tbody.appendChild(r.row); });
    }

    function init(root) {
        (root || document).querySelectorAll("table.bf-sortable").forEach(function (table) {
            if (table.dataset.sortReady) return;
            table.dataset.sortReady = "1";
            var headerRow = table.tHead && table.tHead.rows[table.tHead.rows.length - 1];
            if (!headerRow) return;
            var saved = recall(table);
            Array.prototype.forEach.call(headerRow.cells, function (th, index) {
                var label = th.textContent.trim();
                if (!label || th.hasAttribute("data-nosort")) return;
                var button = document.createElement("button");
                button.type = "button";
                button.className = "bf-sort";
                button.title = "Trier par « " + label + " »";
                while (th.firstChild) button.appendChild(th.firstChild);
                th.appendChild(button);
                button.addEventListener("click", function () {
                    var ascending = th.getAttribute("aria-sort") !== "ascending";
                    sortBy(table, th, index, ascending);
                    remember(table, label, ascending);
                });
                if (saved && saved.col === label) sortBy(table, th, index, saved.asc !== false);
            });
        });
    }

    document.addEventListener("DOMContentLoaded", function () { init(document); });
    document.addEventListener("htmx:afterSettle", function (e) { init(e.target); });
})();
