// Notification bell: polls every 30 seconds, marks an item read when it is opened.
(function () {
    const badge = document.getElementById('notificationBadge');
    const list = document.getElementById('notificationList');
    const markAll = document.getElementById('markAllReadBtn');
    if (!badge || !list) return;

    const token = () => document.querySelector('input[name="__RequestVerificationToken"]')?.value || '';
    const post = url => fetch(url, { method: 'POST', headers: { 'RequestVerificationToken': token() } });
    const el = (tag, className, text) => {
        const node = document.createElement(tag);
        if (className) node.className = className;
        if (text !== undefined) node.textContent = text;
        return node;
    };
    // Only follow links that stay on this site
    const safeLink = url => (typeof url === 'string' && url.startsWith('/') && !url.startsWith('//')) ? url : '#';

    function render(data) {
        badge.textContent = data.unreadCount > 99 ? '99+' : data.unreadCount;
        badge.classList.toggle('d-none', !data.unreadCount);

        list.replaceChildren();
        if (!data.items.length) {
            list.append(el('div', 'search-empty', 'No notifications yet'));
            return;
        }
        for (const item of data.items) {
            const link = el('a', 'notification-item' + (item.isRead ? '' : ' unread'));
            link.href = safeLink(item.linkUrl);
            const head = el('span', 'notification-head');
            head.append(el('strong', '', item.title), el('span', 'notification-time', item.timeAgo));
            link.append(head, el('span', 'notification-text', item.message));
            link.addEventListener('click', async e => {
                e.preventDefault();
                if (!item.isRead) await post('/Notifications/MarkAsRead?id=' + encodeURIComponent(item.id));
                if (link.getAttribute('href') === '#') load();
                else window.location.href = link.href;
            });
            list.append(link);
        }
    }

    async function load() {
        try {
            const response = await fetch('/Notifications/GetSummary');
            if (response.ok) render(await response.json());
        } catch (error) {
            console.error('Failed to load notifications', error);
        }
    }

    markAll?.addEventListener('click', async e => {
        e.preventDefault();
        e.stopPropagation();
        await post('/Notifications/MarkAllAsRead');
        load();
    });

    load();
    setInterval(load, 30000);
})();
