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

   // Scrolls a side list so that one of its links is in view. (scrollIntoView would also move the page itself.)
   function showInList(list, link) {
      var y = link.getBoundingClientRect().top - list.getBoundingClientRect().top, height = list.clientHeight;
      if (y < height * 0.1 || y > height * 0.7) list.scrollTop += y - height / 2;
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
      var sidebar = document.getElementById('md2h-sidebar');
      if (!btn || !sidebar) return;
      function setOpen(open) {
         document.body.classList.toggle('nav-open', open);
         btn.setAttribute('aria-expanded', open ? 'true' : 'false');
      }
      function isOpen() { return document.body.classList.contains('nav-open'); }
      var current = sidebar.querySelector('a[aria-current="page"]') || sidebar.querySelector('a');
      btn.addEventListener('click', function () {
         setOpen(!isOpen());
         if (isOpen()) current.focus();
      });
      document.addEventListener('keydown', function (e) {
         if (e.key !== 'Escape' || !isOpen()) return;
         setOpen(false);
         btn.focus();
      });
      document.addEventListener('click', function (e) {
         if (isOpen() && !sidebar.contains(e.target) && !btn.contains(e.target)) setOpen(false);
      });
      showInList(sidebar, current); // a long page list starts at the current page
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

   /* ---------- Mark the current section in "On this page" ---------- */
   function setupToc() {
      var toc = document.querySelector('.toc');
      function target(a) { return document.getElementById(decodeURIComponent(a.hash.slice(1))); }
      var links = toc ? Array.prototype.slice.call(toc.querySelectorAll('a')).filter(target) : []; // a heading inside a <template> can't be found
      if (!links.length) return;
      var headings = links.map(target);
      var marked = null;

      function current() {
         // The last heading that has reached the top of the window (where a link to it would put it).
         var i = headings.length - 1;
         while (i >= 0 && headings[i].getBoundingClientRect().top > 80) i--;
         // At the end of the page the last sections can't get that far: take the one that was opened, or the very last.
         if (window.innerHeight + window.scrollY >= doc.scrollHeight - 2) {
            var opened = links.map(function (a) { return a.hash; }).indexOf(window.location.hash);
            if (opened > i) i = opened;
            else if (window.scrollY > 0) i = headings.length - 1;
         }
         return links[i];
      }
      function update() {
         var link = current();
         if (link === marked) return;
         if (marked) marked.classList.remove('active');
         if (link) { link.classList.add('active'); showInList(toc, link); }
         marked = link;
      }
      window.addEventListener('scroll', update, { passive: true });
      window.addEventListener('resize', update);
      window.addEventListener('hashchange', update);
      update();
   }

   /* ---------- Search ---------- */
   // Capitals and accents don't matter: "uber" finds "Über" and "grosse" finds "Größe".
   function foldChar(c) {
      return c.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase().replace(/ß/g, 'ss');
   }
   function fold(s) { return s.replace(/[^\x00-\x7f]/g, foldChar).toLowerCase(); }

   // Turns a position in fold(s) into the position in s. They differ after a "ß" or a separate accent character.
   function unfold(s, at) {
      for (var i = 0, n = 0; i < s.length; i++) {
         n += s.charCodeAt(i) < 128 ? 1 : foldChar(s.charAt(i)).length;
         if (n > at) return i;
      }
      return s.length;
   }

   // The text as HTML with every word marked. All words are looked for at once, in the plain text, so that a
   // word can't match inside the <mark> tags or "&amp;" that belong to another one.
   function highlight(s, words) {
      var longestFirst = words.slice().sort(function (a, b) { return b.length - a.length; });
      var find = new RegExp(longestFirst.map(function (w) { return w.replace(/[.*+?^${}()|[\]\\]/g, '\\$&'); }).join('|'), 'g');
      var folded = fold(s), html = '', done = 0, m;
      while ((m = find.exec(folded))) {
         var start = unfold(s, m.index);
         var end = Math.max(unfold(s, find.lastIndex), unfold(s, find.lastIndex - 1) + 1); // half a "ß" marks all of it
         if (start < done) continue;
         html += escapeHtml(s.slice(done, start)) + '<mark>' + escapeHtml(s.slice(start, end)) + '</mark>';
         done = end;
      }
      return html + escapeHtml(s.slice(done));
   }

   function setupSearch() {
      var input = document.getElementById('md2h-search');
      var box = document.querySelector('.search-results');
      if (!input || !box) return;
      var list = document.getElementById('md2h-search-list');
      var note = box.querySelector('.search-note');
      var status = document.querySelector('.search [role="status"]');
      var MAX = 12;
      var active = -1, pages = null, loading = false;

      // The index holds the text of the whole site, so it is only fetched when someone searches.
      // As a script, because pages opened from disk can't read other files.
      function load() {
         if (loading) return;
         loading = true;
         var script = document.createElement('script');
         script.src = input.getAttribute('data-index');
         script.onload = function () {
            pages = window.MD2H_SEARCH.map(function (p) {
               if (!p.s.length || p.s[0][0]) p.s.unshift(['', '', '']); // the first one stands for the top of the page
               return {
                  title: p.t, url: p.u, folder: p.f, foldedTitle: fold(p.t),
                  sections: p.s.map(function (s) { return { id: s[0], heading: s[1], text: s[2], foldedHeading: fold(s[1]), foldedText: fold(s[2]) }; })
               };
            });
            render();
         };
         script.onerror = function () {
            loading = false;
            note.textContent = 'The search index could not be loaded.';
            show(true);
         };
         document.head.appendChild(script);
      }

      // A page matches when every word is somewhere on it. The link goes to the section with most of the words.
      function match(page, words) {
         var score = 0, inTitle = 0;
         var points = page.sections.map(function () { return 0; });
         for (var i = 0; i < words.length; i++) {
            var w = words[i], at = page.foldedTitle.indexOf(w), heading = false, text = false;
            if (at >= 0) inTitle++;
            page.sections.forEach(function (s, n) {
               if (s.foldedHeading.indexOf(w) >= 0) { heading = true; points[n] += 13; }
               else if (s.foldedText.indexOf(w) >= 0) { text = true; points[n] += 10; }
            });
            var wordScore = (at === 0 ? 12 : at > 0 ? 8 : 0) + (heading ? 4 : 0) + (text ? 1 : 0);
            if (!wordScore) return null;
            score += wordScore;
         }
         // When the title has all the words, open the page at the top.
         var best = inTitle === words.length ? 0 : points.indexOf(Math.max.apply(null, points));
         return { page: page, section: page.sections[best], score: score };
      }

      function snippet(section, words) {
         var text = section.text, at = -1;
         for (var i = 0; i < words.length && at < 0; i++) at = section.foldedText.indexOf(words[i]);
         var start = Math.max(0, at < 0 ? 0 : unfold(text, at) - 50);
         return (start > 0 ? '…' : '') + text.substr(start, 140) + (start + 140 < text.length ? '…' : '');
      }

      function show(open) {
         box.hidden = !open;
         input.setAttribute('aria-expanded', open ? 'true' : 'false');
         input.removeAttribute('aria-activedescendant');
         active = -1;
      }

      function render() {
         var words = fold(input.value).split(/\s+/).filter(Boolean);
         if (words.length && !pages) return load(); // comes back here when the index is there
         var results = !words.length ? [] : pages.map(function (p) { return match(p, words); })
            .filter(Boolean)
            .sort(function (a, b) { return b.score - a.score; });
         list.innerHTML = results.slice(0, MAX).map(function (r, i) {
            var hash = r.section.id ? '#' + encodeURIComponent(r.section.id) : '';
            return '<a role="option" aria-selected="false" id="md2h-search-' + i + '" href="' + root + r.page.url.split('/').map(encodeURIComponent).join('/') + hash + '">' +
               '<span class="r-title">' + highlight(r.page.title, words) + (hash ? ' › ' + highlight(r.section.heading, words) : '') + '</span>' +
               (r.page.folder ? '<span class="r-path">' + escapeHtml(r.page.folder) + '</span>' : '') +
               '<span class="r-snippet">' + highlight(snippet(r.section, words), words) + '</span></a>';
         }).join('');
         var more = results.length - MAX;
         note.textContent = !results.length ? 'No pages match “' + input.value.trim() + '”'
            : more > 0 ? more + (more === 1 ? ' more page matches.' : ' more pages match.') + ' Add another word to narrow it down.' : '';
         status.textContent = !words.length ? '' : results.length === 1 ? '1 page matches' : (results.length || 'No') + ' pages match';
         show(words.length > 0);
      }

      function move(delta) {
         var items = list.querySelectorAll('a');
         if (!items.length) return;
         active = active < 0 && delta < 0 ? items.length - 1 : (active + delta + items.length) % items.length;
         items.forEach(function (a, i) {
            a.classList.toggle('active', i === active);
            a.setAttribute('aria-selected', i === active ? 'true' : 'false');
         });
         input.setAttribute('aria-activedescendant', items[active].id);
         items[active].scrollIntoView({ block: 'nearest' });
      }

      input.addEventListener('input', render);
      input.addEventListener('focus', function () { load(); if (input.value) render(); });
      input.addEventListener('keydown', function (e) {
         if (e.key === 'ArrowDown') { e.preventDefault(); move(1); }
         else if (e.key === 'ArrowUp') { e.preventDefault(); move(-1); }
         else if (e.key === 'Enter') {
            var items = list.querySelectorAll('a');
            var target = items[active >= 0 ? active : 0];
            if (target) { e.preventDefault(); show(false); window.location.href = target.href; }
         } else if (e.key === 'Escape') { input.value = ''; render(); input.blur(); }
      });
      document.addEventListener('click', function (e) {
         // A result can be a section of this very page: then nothing loads, and the list has to get out of the way.
         if (!e.target.closest('.search') || e.target.closest('.search-results a') && !e.ctrlKey) show(false);
      });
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
