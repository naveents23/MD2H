/* md2h page script. Every feature checks its elements exist, so the same file works for the
   full site and for single pages (editor preview and HTML export). No libraries. */
(function () {
   'use strict';
   var doc = document.documentElement;
   var root = doc.getAttribute('data-root') || '';

   function ready(fn) {
      if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', fn);
      else fn();
   }

   function escapeHtml(s) {
      return s.replace(/[&<>"']/g, function (c) {
         return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c];
      });
   }

   /* ---------- Light / dark ---------- */
   function currentTheme() {
      var t = doc.getAttribute('data-theme');
      if (t) return t;
      return window.matchMedia && window.matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light';
   }

   function setupTheme() {
      var btn = document.querySelector('.theme-btn');
      if (!btn) return;
      btn.addEventListener('click', function () {
         var next = currentTheme() === 'dark' ? 'light' : 'dark';
         doc.setAttribute('data-theme', next);
         try { localStorage.setItem('md2h-theme', next); } catch (e) { /* storage blocked: still switch for this page */ }
      });
   }

   /* ---------- Sidebar on small screens ---------- */
   function setupMenu() {
      var btn = document.querySelector('.menu-btn');
      var sidebar = document.getElementById('sidebar');
      if (!btn || !sidebar) return;
      function setOpen(open) {
         document.body.classList.toggle('nav-open', open);
         btn.setAttribute('aria-expanded', open ? 'true' : 'false');
      }
      btn.addEventListener('click', function () { setOpen(!document.body.classList.contains('nav-open')); });
      document.addEventListener('keydown', function (e) { if (e.key === 'Escape') setOpen(false); });
      document.addEventListener('click', function (e) {
         if (document.body.classList.contains('nav-open') && !sidebar.contains(e.target) && !btn.contains(e.target)) setOpen(false);
      });
      // Keep the current page visible in a long page list. Only the sidebar scrolls
      // (scrollIntoView would also move the page itself).
      var current = sidebar.querySelector('a[aria-current="page"]');
      if (current) {
         var top = current.getBoundingClientRect().top - sidebar.getBoundingClientRect().top + sidebar.scrollTop;
         if (top > sidebar.clientHeight * 0.7) sidebar.scrollTop = top - sidebar.clientHeight / 2;
      }
   }

   /* ---------- Copy buttons on code blocks ---------- */
   function setupCopy() {
      document.addEventListener('click', function (e) {
         var btn = e.target.closest && e.target.closest('.copy-btn');
         if (!btn) return;
         var code = btn.closest('.code-container').querySelector('code');
         var text = code ? code.textContent : '';
         function done() {
            btn.textContent = 'Copied';
            btn.classList.add('copied');
            setTimeout(function () { btn.textContent = 'Copy'; btn.classList.remove('copied'); }, 1400);
         }
         function fallback() {
            var ta = document.createElement('textarea');
            ta.value = text;
            ta.style.position = 'fixed';
            ta.style.opacity = '0';
            document.body.appendChild(ta);
            ta.select();
            try { document.execCommand('copy'); } catch (err) { /* nothing more to try */ }
            document.body.removeChild(ta);
            done();
         }
         if (navigator.clipboard && navigator.clipboard.writeText) navigator.clipboard.writeText(text).then(done, fallback);
         else fallback();
      });
   }

   /* ---------- "#" links on headings ---------- */
   function setupAnchors() {
      document.querySelectorAll('.markdown-body :is(h1,h2,h3,h4,h5,h6)[id]').forEach(function (h) {
         var a = document.createElement('a');
         a.className = 'heading-anchor';
         a.href = '#' + h.id;
         a.setAttribute('aria-label', 'Link to this section');
         a.textContent = '#';
         h.insertBefore(a, h.firstChild);
      });
   }

   /* ---------- Highlight the current section in "On this page" ---------- */
   function setupToc() {
      var links = Array.prototype.slice.call(document.querySelectorAll('.toc a[href^="#"]'));
      if (!links.length || !('IntersectionObserver' in window)) return;
      var byId = {};
      var headings = links.map(function (a) {
         var id = decodeURIComponent(a.getAttribute('href').slice(1));
         byId[id] = a;
         return document.getElementById(id);
      }).filter(Boolean);
      var visible = {};
      function update() {
         var active = null;
         for (var i = 0; i < headings.length; i++) {
            if (visible[headings[i].id]) { active = headings[i]; break; }
         }
         if (!active) { // between headings: use the last one above the viewport
            for (var j = headings.length - 1; j >= 0; j--) {
               if (headings[j].getBoundingClientRect().top < 120) { active = headings[j]; break; }
            }
         }
         links.forEach(function (a) { a.classList.remove('active'); });
         if (active && byId[active.id]) byId[active.id].classList.add('active');
      }
      var observer = new IntersectionObserver(function (entries) {
         entries.forEach(function (en) { visible[en.target.id] = en.isIntersecting; });
         update();
      }, { rootMargin: '-64px 0px -60% 0px' });
      headings.forEach(function (h) { observer.observe(h); });
   }

   /* ---------- Search (index in search-index.js, so it also works when opened from disk) ---------- */
   function setupSearch() {
      var input = document.getElementById('search');
      var box = document.querySelector('.search-results');
      if (!input || !box) return;
      var active = -1;

      function terms(q) { return q.toLowerCase().split(/\s+/).filter(Boolean); }

      function score(page, words) {
         var title = page.t.toLowerCase(), heads = page.h.join(' ').toLowerCase(), text = page.x.toLowerCase();
         var total = 0;
         for (var i = 0; i < words.length; i++) {
            var w = words[i], s = 0;
            if (title.indexOf(w) >= 0) s += title.indexOf(w) === 0 ? 12 : 8;
            if (heads.indexOf(w) >= 0) s += 4;
            if (text.indexOf(w) >= 0) s += 1;
            if (s === 0) return 0; // every word must appear somewhere
            total += s;
         }
         return total;
      }

      function highlight(s, words) {
         var out = escapeHtml(s);
         words.forEach(function (w) {
            var re = new RegExp('(' + escapeHtml(w).replace(/[.*+?^${}()|[\]\\]/g, '\\$&') + ')', 'ig');
            out = out.replace(re, '<mark>$1</mark>');
         });
         return out;
      }

      function snippet(page, words) {
         var text = page.x, lower = text.toLowerCase(), at = -1;
         for (var i = 0; i < words.length && at < 0; i++) at = lower.indexOf(words[i]);
         if (at < 0) return '';
         var start = Math.max(0, at - 50);
         return (start > 0 ? '…' : '') + text.substr(start, 140) + (start + 140 < text.length ? '…' : '');
      }

      function render() {
         var words = terms(input.value);
         active = -1;
         if (!words.length) { box.hidden = true; box.innerHTML = ''; return; }
         var pages = window.MD2H_SEARCH || [];
         var results = pages.map(function (p) { return { p: p, s: score(p, words) }; })
            .filter(function (r) { return r.s > 0; })
            .sort(function (a, b) { return b.s - a.s; })
            .slice(0, 12);
         if (!results.length) {
            box.innerHTML = '<div class="r-empty">No pages match “' + escapeHtml(input.value.trim()) + '”</div>';
         } else {
            box.innerHTML = results.map(function (r) {
               return '<a role="option" href="' + root + r.p.u.split('/').map(encodeURIComponent).join('/') + '">' +
                  '<span class="r-title">' + highlight(r.p.t, words) + '</span>' +
                  (r.p.f ? '<span class="r-path">' + escapeHtml(r.p.f) + '</span>' : '') +
                  '<span class="r-snippet">' + highlight(snippet(r.p, words), words) + '</span></a>';
            }).join('');
         }
         box.hidden = false;
      }

      function move(delta) {
         var items = box.querySelectorAll('a');
         if (!items.length) return;
         active = (active + delta + items.length) % items.length;
         items.forEach(function (a, i) { a.classList.toggle('active', i === active); });
         items[active].scrollIntoView({ block: 'nearest' });
      }

      input.addEventListener('input', render);
      input.addEventListener('focus', function () { if (input.value) render(); });
      input.addEventListener('keydown', function (e) {
         if (e.key === 'ArrowDown') { e.preventDefault(); move(1); }
         else if (e.key === 'ArrowUp') { e.preventDefault(); move(-1); }
         else if (e.key === 'Enter') {
            var items = box.querySelectorAll('a');
            var target = items[active >= 0 ? active : 0];
            if (target) { e.preventDefault(); window.location.href = target.href; }
         } else if (e.key === 'Escape') { input.value = ''; render(); input.blur(); }
      });
      document.addEventListener('click', function (e) { if (!e.target.closest('.search')) box.hidden = true; });
      // "/" jumps to search, unless you're typing somewhere already.
      document.addEventListener('keydown', function (e) {
         var tag = (e.target.tagName || '').toLowerCase();
         if (e.key === '/' && tag !== 'input' && tag !== 'textarea' && !e.target.isContentEditable) {
            e.preventDefault();
            input.focus();
         }
      });
   }

   ready(function () {
      setupTheme();
      setupMenu();
      setupCopy();
      setupAnchors();
      setupToc();
      setupSearch();
   });
})();
