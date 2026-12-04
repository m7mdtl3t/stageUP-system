document.querySelectorAll('[data-filter-list]').forEach(input => {
    const list = document.getElementById(input.dataset.filterList);
    const rows = [...list.querySelectorAll('[data-filter-text]')];
    const empty = document.querySelector('[data-empty-for="' + list.id + '"]');
    const normalize = text => text.toLocaleLowerCase().replace(/[٠-٩]/g, digit => '٠١٢٣٤٥٦٧٨٩'.indexOf(digit)).trim();
    const filter = () => {
        const query = normalize(input.value);
        rows.forEach(row => row.hidden = !normalize(row.dataset.filterText).includes(query));
        empty.hidden = rows.some(row => !row.hidden);
    };
    input.addEventListener('input', filter);
    filter();
});

const sale = document.getElementById('food-sale');
if (sale) {
    const quantities = [...sale.querySelectorAll('[data-price]')];
    const total = document.getElementById('food-total');
    const updateTotal = () => {
        const piasters = quantities.reduce((sum, field) =>
            sum + Number(field.dataset.price) * (field.valueAsNumber || 0), 0);
        total.textContent = (piasters / 100).toFixed(2) + ' ج.م';
    };
    sale.querySelectorAll('[data-quantity-step]').forEach(button => {
        button.addEventListener('click', () => {
            const field = document.getElementById(button.dataset.quantityId);
            const quantity = (field.valueAsNumber || 0) + Number(button.dataset.quantityStep);
            field.value = Math.max(0, Math.min(99, quantity));
            updateTotal();
        });
    });
    sale.addEventListener('input', updateTotal);
    sale.addEventListener('submit', event => {
        if (!quantities.some(field => field.valueAsNumber > 0)) {
            event.preventDefault();
            if (quantities.length === 0) return;
            quantities[0].setCustomValidity('اختار كمية لصنف واحد على الأقل.');
            quantities[0].reportValidity();
            quantities[0].setCustomValidity('');
        }
    });
    updateTotal();
}
