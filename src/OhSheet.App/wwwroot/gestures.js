// Card gestures for the table: tap a card, or pull it up to play it.
// The browser scrolls the hand sideways natively (touch-action: pan-x), so it keeps its momentum and snapping;
// a mostly-upward drag is taken over here instead. The first 8 px decide which it is, so the two never fight.
window.ohSheet = {
    attach(el, dotnet, zone, pullDistance) {
        // el is null when Blazor hands over a reference to an element that has since gone (the hand, once empty).
        if (!el || el.__ohSheet) return;
        el.__ohSheet = true;
        let s = null;
        if (zone === 'hand') window.ohSheet.fan(el);

        el.addEventListener('pointerdown', e => {
            const card = e.target.closest('[data-card]');
            if (!card || (e.pointerType === 'mouse' && e.button !== 0)) return;
            s = { id: e.pointerId, card, type: e.pointerType, x0: e.clientX, y0: e.clientY, lastX: e.clientX, lastY: e.clientY, lastT: e.timeStamp, vy: 0, mode: null };
        });

        el.addEventListener('pointermove', e => {
            if (!s || e.pointerId !== s.id) return;
            const dx = e.clientX - s.x0, dy = e.clientY - s.y0;
            if (!s.mode && Math.hypot(dx, dy) > 8) {
                s.mode = dy < 0 && Math.abs(dy) > Math.abs(dx) ? 'pull' : 'pan';
                if (s.mode === 'pull') {
                    s.card.setPointerCapture(e.pointerId);
                    // Pulling a selected card plays the whole selection, so every selected card lifts with it.
                    s.cards = s.card.classList.contains('sel')
                        ? [s.card, ...[...el.querySelectorAll('[data-card].sel')].filter(c => c !== s.card)]
                        : [s.card];
                    s.ghosts = s.cards.map(c => window.ohSheet.lift(c));
                    s.ghosts[0].style.zIndex = '1001';   // the card under the finger stays on top
                }
            }
            if (s.mode === 'pull') {
                for (const g of s.ghosts) g.style.transform = `translate(${dx * 0.25}px, ${Math.min(0, dy)}px)`;
                const dt = e.timeStamp - s.lastT;
                if (dt > 0) s.vy = (e.clientY - s.lastY) / dt;
            } else if (s.mode === 'pan' && s.type === 'mouse') {
                el.scrollLeft -= e.clientX - s.lastX;   // a mouse can't pan natively; drag-to-scroll for the PC build
            }
            s.lastX = e.clientX; s.lastY = e.clientY; s.lastT = e.timeStamp;
        });

        const end = e => {
            if (!s || e.pointerId !== s.id) return;
            const st = s; s = null;
            const dy = e.clientY - st.y0;
            if (st.mode === 'pull') {
                for (const g of st.ghosts) g.remove();
                for (const c of st.cards) c.style.opacity = '';
                const played = e.type === 'pointerup' && (dy < -pullDistance || (st.vy < -0.6 && dy < -35));
                if (played) dotnet.invokeMethodAsync('OnPull', zone, st.card.dataset.card);
            } else if (!st.mode && e.type === 'pointerup') {
                dotnet.invokeMethodAsync('OnTap', zone, st.card.dataset.card);
            }
        };
        el.addEventListener('pointerup', end);
        el.addEventListener('pointercancel', end);
    },

    // The hand scrolls sideways, and a scrolling area clips anything that leaves it, so a card pulled straight up
    // would be cut off and look as if it slid under the table cards. While it's pulled, a floating copy of the
    // card is dragged above everything instead, and the real card is hidden until it's let go.
    lift(card) {
        const r = card.getBoundingClientRect();   // includes the fan's tilt, so centre the copy on it
        const w = card.offsetWidth, h = card.offsetHeight;
        const ghost = card.cloneNode(true);
        ghost.removeAttribute('data-card');
        ghost.classList.add('lifting');
        Object.assign(ghost.style, {
            position: 'fixed',
            left: `${r.left + r.width / 2 - w / 2}px`,
            top: `${r.top + r.height / 2 - h / 2}px`,
            width: `${w}px`, height: `${h}px`, margin: '0',
            rotate: card.style.rotate || '0deg', translate: '0 0', scale: card.style.scale || '1',
            zIndex: '1000', pointerEvents: 'none',
        });
        document.body.appendChild(ghost);
        card.style.opacity = '0';
        return ghost;
    },

    // Lays the hand out on a shallow arc: each card tilts and dips by how far it is from the middle of the screen,
    // and the centred card is enlarged and drawn on top. It re-lays as the hand scrolls or its cards change.
    // Uses the separate rotate/translate/scale properties, so the pull-up and selection transforms still apply.
    fan(el) {
        let queued = false;
        const layout = () => {
            queued = false;
            const mid = el.scrollLeft + el.clientWidth / 2;
            const cards = el.querySelectorAll('.card');
            for (const card of cards) {
                const w = card.offsetWidth || 84;
                const d = (card.offsetLeft + w / 2 - mid) / (w * 0.7);   // distance from the middle, in card steps
                const a = Math.max(-4, Math.min(4, d));
                card.style.rotate = `${a * 5}deg`;
                card.style.translate = `0 ${Math.round(a * a * 5)}px`;
                card.style.scale = `${Math.max(1, 1.16 - Math.abs(d) * 0.16)}`;
                card.style.zIndex = `${100 - Math.round(Math.abs(d) * 10)}`;
            }
        };
        const queue = () => { if (!queued) { queued = true; requestAnimationFrame(layout); } };
        el.addEventListener('scroll', queue, { passive: true });
        window.addEventListener('resize', queue);
        new MutationObserver(queue).observe(el, { childList: true, subtree: false });
        queue();
    },

    // Brings a hand card to the centre, so a newly drawn or selected card isn't left off screen.
    centre(el, key) {
        const card = el.querySelector(`[data-card="${key}"]`);
        if (card) card.scrollIntoView({ behavior: 'smooth', inline: 'center', block: 'nearest' });
    }
};
