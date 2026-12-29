// ITI Online Examination System — Theme, Mobile Menu, Editor Dialogs, Card Tables, Double-Submit Guard, & Cascading Dropdowns
(function () {
    const root = document.documentElement;

    function safeSetStorage(key, val) {
        try { localStorage.setItem(key, val); } catch { }
    }

    function clearExamDraftsOnLogout() {
        try {
            const keysToRemove = [];
            for (let i = 0; i < localStorage.length; i++) {
                const k = localStorage.key(i);
                if (k && k.startsWith('iti_exam_')) keysToRemove.push(k);
            }
            keysToRemove.forEach(k => localStorage.removeItem(k));
        } catch { }
    }

    function syncThemeMeta(theme) {
        const meta = document.getElementById('metaThemeColor');
        if (meta) meta.setAttribute('content', theme === 'dark' ? '#0A1022' : '#EEF2FA');
        document.querySelectorAll('[data-theme-toggle]').forEach(function (btn) {
            btn.setAttribute('aria-pressed', theme === 'dark' ? 'true' : 'false');
        });
    }

    document.addEventListener('DOMContentLoaded', function () {
        syncThemeMeta(root.getAttribute('data-theme') || 'light');

        document.querySelectorAll('[data-print]').forEach(function (btn) {
            btn.addEventListener('click', function () { window.print(); });
        });

        // Exam Manage page: split the chosen "branch|track" cohort into the two posted fields
        const cohortSelect = document.getElementById('cohortSelect');
        if (cohortSelect) {
            const syncCohort = function () {
                const [branchId, trackId] = cohortSelect.value.split('|');
                document.getElementById('regBranchId').value = branchId;
                document.getElementById('regTrackId').value = trackId;
            };
            cohortSelect.addEventListener('change', syncCohort);
            syncCohort();
        }

        document.querySelectorAll('[data-theme-toggle]').forEach(function (btn) {
            btn.addEventListener('click', function () {
                const next = root.getAttribute('data-theme') === 'dark' ? 'light' : 'dark';
                root.setAttribute('data-theme', next);
                safeSetStorage('iti_theme', next);
                syncThemeMeta(next);
            });
        });

        // Collapsible mobile sidebar navigation
        const mobileNavBtn = document.getElementById('mobileNavToggle');
        const sidebar = document.querySelector('.sidebar');
        if (mobileNavBtn && sidebar) {
            mobileNavBtn.addEventListener('click', function () {
                const isOpen = sidebar.classList.toggle('nav-open');
                mobileNavBtn.setAttribute('aria-expanded', isOpen ? 'true' : 'false');
            });
        }

        // Clear any local exam drafts on Sign Out so shared lab PCs never retain answers (EX-07)
        document.querySelectorAll('form[data-logout-form]').forEach(function (logoutForm) {
            logoutForm.addEventListener('submit', clearExamDraftsOnLogout);
        });

        // Clear a specific submitted exam draft when landing on Review page (EX-06)
        const clearDraftHolder = document.querySelector('[data-clear-exam-draft]');
        if (clearDraftHolder) {
            const key = clearDraftHolder.getAttribute('data-clear-exam-draft');
            if (key) {
                try {
                    localStorage.removeItem(key);
                    localStorage.removeItem(`${key}_flags`);
                } catch { }
            }
        }

        // Confirm destructive forms + global double-submit & loading state guard (UI-05 & UI-09)
        document.querySelectorAll('form').forEach(function (form) {
            if (form.id === 'examSubmitForm') return; // Managed by exam-timer.js

            form.addEventListener('submit', function (e) {
                if (form.dataset.submitting === 'true') {
                    e.preventDefault();
                    return;
                }

                const msg = form.getAttribute('data-confirm');
                if (msg && !window.confirm(msg)) {
                    e.preventDefault();
                    return;
                }

                if ((form.getAttribute('method') || 'get').toLowerCase() === 'post') {
                    form.dataset.submitting = 'true';
                    const submitter = e.submitter || form.querySelector('button[type="submit"]');
                    if (submitter && !submitter.hasAttribute('data-no-loading')) {
                        submitter.disabled = true;
                        const label = submitter.getAttribute('data-loading-text') || 'Saving…';
                        submitter.dataset.originalText = submitter.textContent;
                        submitter.textContent = label;
                    }
                }
            });
        });

        // On phones each table row becomes a card (site.css), so every cell carries its column name.
        // The roles keep the table readable by screen readers once CSS changes its display.
        document.querySelectorAll('.data-table').forEach(function (table) {
            const names = Array.from(table.querySelectorAll('thead th'), th => th.textContent.trim());
            table.setAttribute('role', 'table');
            table.querySelectorAll('thead, tbody').forEach(el => el.setAttribute('role', 'rowgroup'));
            table.querySelectorAll('tr').forEach(el => el.setAttribute('role', 'row'));
            table.querySelectorAll('th').forEach(function (el) {
                el.setAttribute('role', 'columnheader');
                el.setAttribute('data-label', el.textContent.trim());
            });
            table.querySelectorAll('tbody tr').forEach(function (row) {
                Array.from(row.cells).forEach(function (cell, i) {
                    cell.setAttribute('role', 'cell');
                    cell.setAttribute('data-label', names[i] || '');
                });
            });
        });

        // Generic cascading select helper (Branch -> Track or Track -> Course)
        function wireCascade(childAttr, mapAttr, parentKey, childKey) {
            document.querySelectorAll(`select[${childAttr}]`).forEach(function (childSelect) {
                const parentId = childSelect.getAttribute(childAttr);
                const parentSelect = parentId ? document.getElementById(parentId) : null;
                const mapJson = childSelect.getAttribute(mapAttr);
                if (!parentSelect || !mapJson) return;

                let pairs = [];
                try { pairs = JSON.parse(mapJson); } catch { return; }

                const allOptions = Array.from(childSelect.options).map(o => ({
                    value: o.value,
                    text: o.text
                }));

                function sync() {
                    const pVal = parseInt(parentSelect.value, 10);
                    const currentVal = childSelect.value;
                    childSelect.innerHTML = '';

                    allOptions.forEach(opt => {
                        if (!opt.value || isNaN(pVal)) {
                            childSelect.add(new Option(opt.text, opt.value));
                        } else {
                            const cVal = parseInt(opt.value, 10);
                            if (pairs.some(p => p[parentKey] === pVal && p[childKey] === cVal)) {
                                childSelect.add(new Option(opt.text, opt.value));
                            }
                        }
                    });

                    if (Array.from(childSelect.options).some(o => o.value === currentVal)) {
                        childSelect.value = currentVal;
                    }
                    childSelect.dispatchEvent(new Event('change'));
                }

                parentSelect.addEventListener('change', sync);
                if (parentSelect.value) sync();
            });
        }

        wireCascade('data-branch-source', 'data-branch-map', 'b', 't');
        wireCascade('data-track-source', 'data-track-map', 't', 'c');

        // Editor dialogs. A button names its dialog, a mode (add unless data-mode says otherwise) and optional field values.
        // The dialog holds a title and a post URL per mode: data-<mode>-title, data-<mode>-url.
        document.querySelectorAll('[data-dialog]').forEach(function (btn) {
            btn.addEventListener('click', function () { openDialog(btn); });
        });
        document.querySelectorAll('[data-dialog-close]').forEach(function (btn) {
            btn.addEventListener('click', function () { btn.closest('dialog').close(); });
        });
        const openNow = document.querySelector('dialog[data-open-now="true"]');
        if (openNow) openNow.showModal();

        function openDialog(btn) {
            const dialog = document.getElementById(btn.getAttribute('data-dialog'));
            const form = dialog.querySelector('form');
            const mode = btn.getAttribute('data-mode') || 'add';
            const title = dialog.getAttribute(`data-${mode}-title`);
            const values = JSON.parse(btn.getAttribute('data-values') || '{}');

            form.reset();
            form.action = dialog.getAttribute(`data-${mode}-url`);
            dialog.querySelector('h2').textContent = title;
            form.querySelector('button[type="submit"]').textContent = mode === 'edit' ? 'Save changes' : title;

            form.querySelectorAll('[data-only]').forEach(function (part) {
                const isShown = part.getAttribute('data-only') === mode;
                part.hidden = !isShown;
                part.querySelectorAll('input').forEach(input => { input.disabled = !isShown; });
            });

            // In document order, so a parent list (branch) rebuilds its child (track) before the child gets its value
            Array.from(form.elements).forEach(function (field) {
                if (!field.name || field.name.startsWith('__')) return;
                if (values[field.name] != null) field.value = values[field.name];
                else if (field.type === 'hidden') field.value = '';
                if (field.tagName === 'SELECT') field.dispatchEvent(new Event('change'));
            });

            dialog.showModal();
            Array.from(form.elements).find(field => field.matches('input, select, textarea') && field.offsetParent).focus();
        }

        // Reports: choosing from a list with the pointer opens the report at once.
        // Arrow keys change a closed list on every press, so keyboard users confirm with the button.
        document.querySelectorAll('form[data-auto-submit] select').forEach(function (select) {
            let byKeyboard = false;
            select.addEventListener('keydown', function () { byKeyboard = true; });
            select.addEventListener('pointerdown', function () { byKeyboard = false; });
            select.addEventListener('change', function () {
                if (!byKeyboard) select.form.requestSubmit();
            });
        });

        // Instant search in tables that are fully on the page
        document.querySelectorAll('input[data-table-search]').forEach(function (input) {
            const table = document.querySelector(input.getAttribute('data-table-search'));
            if (!table) return;
            const rows = Array.from(table.querySelectorAll('tbody tr'));
            const emptyRow = table.tBodies[0].insertRow();
            const emptyCell = emptyRow.insertCell();
            emptyCell.colSpan = table.querySelectorAll('thead th').length;
            emptyCell.className = 'empty-state';
            emptyCell.textContent = 'Nothing matches this search.';
            emptyRow.hidden = true;

            input.addEventListener('input', function () {
                const term = input.value.trim().toLowerCase();
                rows.forEach(function (row) {
                    const text = Array.from(row.cells)
                        .filter(cell => cell.getAttribute('data-label') !== 'Actions')
                        .map(cell => cell.textContent).join(' ');
                    row.hidden = !text.toLowerCase().includes(term);
                });
                emptyRow.hidden = rows.some(row => !row.hidden);
            });
        });
    });
})();
