// Top bar search: results are built with textContent, so stored names are never run as HTML.
(function () {
    const box = document.getElementById('globalSearch');
    const input = document.getElementById('globalSearchInput');
    const list = document.getElementById('globalSearchResults');
    if (!box || !input || !list) return;

    let timer, request, links = [], active = -1;

    const close = () => { list.classList.add('d-none'); input.setAttribute('aria-expanded', 'false'); active = -1; };
    const open = () => { list.classList.remove('d-none'); input.setAttribute('aria-expanded', 'true'); };
    const el = (tag, className, text) => {
        const node = document.createElement(tag);
        if (className) node.className = className;
        if (text !== undefined) node.textContent = text;
        return node;
    };

    function highlight(index) {
        if (!links.length) return;
        active = (index + links.length) % links.length;
        links.forEach((a, i) => a.classList.toggle('active', i === active));
        links[active].scrollIntoView({ block: 'nearest' });
    }

    function render(hits) {
        list.replaceChildren();
        links = [];
        active = -1;
        if (!hits.length) list.append(el('div', 'search-empty', 'No results found'));

        let group = '';
        for (const hit of hits) {
            if (hit.group !== group) {
                group = hit.group;
                list.append(el('div', 'search-group', group));
            }
            const link = el('a', 'search-hit');
            link.href = hit.url;
            link.setAttribute('role', 'option');
            const icon = el('i', 'bi ' + hit.icon);
            const text = el('span', 'search-hit-text');
            text.append(el('span', 'search-hit-title', hit.title), el('span', 'search-hit-detail', hit.detail));
            link.append(icon, text);
            list.append(link);
            links.push(link);
        }
        open();
    }

    async function search() {
        const term = input.value.trim();
        if (term.length < 2) return close();
        request?.abort();
        request = new AbortController();
        try {
            const response = await fetch(box.dataset.url + '?q=' + encodeURIComponent(term), { signal: request.signal });
            if (response.ok) render(await response.json());
        } catch (error) {
            if (error.name !== 'AbortError') render([]);
        }
    }

    input.addEventListener('input', () => { clearTimeout(timer); timer = setTimeout(search, 200); });
    input.addEventListener('focus', () => { if (input.value.trim().length >= 2) search(); });
    input.addEventListener('keydown', e => {
        if (e.key === 'ArrowDown') { e.preventDefault(); highlight(active + 1); }
        else if (e.key === 'ArrowUp') { e.preventDefault(); highlight(active - 1); }
        else if (e.key === 'Enter') { const target = links[active] || links[0]; if (target) { e.preventDefault(); window.location.href = target.href; } }
        else if (e.key === 'Escape') { close(); input.blur(); }
    });
    document.addEventListener('click', e => { if (!box.contains(e.target)) close(); });
    window.addEventListener('keydown', e => {
        if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') { e.preventDefault(); input.focus(); }
    });
})();
