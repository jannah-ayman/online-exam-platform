// Shows two choice rows for True/False questions and four for multiple choice
(function () {
    const typeSelect = document.getElementById('qTypeSelect');
    if (!typeSelect) return;

    function syncChoiceRows() {
        const isTf = typeSelect.value === 'TF';
        const rows = document.querySelectorAll('.choice-row-input');
        rows.forEach(function (row) {
            const idx = parseInt(row.getAttribute('data-choice-index'), 10);
            const input = row.querySelector('input[data-choice-text]');
            const radio = row.querySelector('input[type="radio"]');
            if (isTf && idx > 2) {
                row.style.display = 'none';
                input.required = false;
                input.disabled = true;
                radio.disabled = true;
                if (radio.checked) {
                    const firstRadio = document.querySelector('input[name="correctChoiceNo"][value="1"]');
                    if (firstRadio) firstRadio.checked = true;
                }
            } else {
                row.style.display = 'flex';
                input.required = true;
                input.disabled = false;
                radio.disabled = false;
            }
        });

        if (isTf) {
            const c1 = document.querySelector('[data-choice-text="1"]');
            const c2 = document.querySelector('[data-choice-text="2"]');
            if (c1 && !c1.value.trim()) c1.value = 'True';
            if (c2 && !c2.value.trim()) c2.value = 'False';
        }
    }

    typeSelect.addEventListener('change', syncChoiceRows);
    syncChoiceRows();
})();
