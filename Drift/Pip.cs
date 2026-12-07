using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Drift.Models;
using Microsoft.UI.Xaml;
using Microsoft.Web.WebView2.Core;

namespace Drift;

/// <summary>
/// Arc's automatic picture-in-picture. Leave a tab with a video playing (with its sound on) and the
/// video floats in Chromium's own picture-in-picture window, over everything, with its controls:
/// play/pause, back to tab, close. Come back to the tab and it's back in the page; Back to tab in
/// the window brings you back to it. A page that floats itself, like a Google Meet call (it says
/// so through the media session), does that instead. Which video, and when, is AutoPip (Core, tested).
/// The page side is in PipScript, injected into every page.
/// </summary>
public sealed partial class MainWindow
{
    /// <summary>The tab whose video (or page) is floating, if any.</summary>
    private BrowserTab? _pipTab;

    /// <summary>
    /// The tab being asked to float itself (a meeting), for the moment it takes: its window arrives
    /// as a new about:blank window, which Drift hosts (PlayerWindow) instead of opening it in Peek
    /// or a tab.
    /// </summary>
    private BrowserTab? _pipOpening;

    /// <summary>What's opening is Drift's own player for a video (PlayerScript), shaped like the video it asked for.</summary>
    private bool _pipOpeningVideo;

    /// <summary>
    /// A page that asked for its own floating window just now (Document Picture-in-Picture), itself:
    /// Meet's Open picture-in-picture, say, not Drift asking it to on leaving. The page says so just
    /// before asking (PipScript), so its window, arriving as a new about:blank window, is hosted
    /// (PlayerWindow) rather than going the way of an ordinary new window, where the engine gave up on
    /// it ("no window") and the page's button did nothing.
    /// </summary>
    /// <remarks>Video: it's Drift's player, which a site's own picture-in-picture button opens (PipScript).</remarks>
    private (BrowserTab Tab, DateTime At, bool Video)? _pipAsked;

    /// <summary>
    /// Whether a new about:blank window from this tab is its floating window (and if so, it's taken);
    /// shaped, when it's Drift's player for a video, which asks for its video's shape.
    /// </summary>
    private bool IsPipWindow(BrowserTab tab, out bool shaped)
    {
        shaped = false;
        if (_pipOpening == tab)
        {
            shaped = _pipOpeningVideo;
            return true;
        }
        if (_pipAsked is not { } asked || asked.Tab != tab || DateTime.UtcNow - asked.At > TimeSpan.FromSeconds(3)) return false;
        _pipAsked = null;
        shaped = asked.Video;
        return true;
    }

    /// <summary>
    /// Floats a video of this tab's in Drift's player, from Drift (the mini player, the right-click menu):
    /// with a user gesture, and the window it opens taken as the player's. Any other floating window closes first.
    /// </summary>
    private async Task FloatVideoAsync(BrowserTab tab, string expression)
    {
        if (tab.View.CoreWebView2 is not { } core) return;
        if (_pipTab is { } other && other != tab && AllTabs.Contains(other)) await EndPipAsync(other);
        _pipOpening = tab;
        _pipOpeningVideo = true;
        try { await EvaluateAsync(core, expression, gesture: true); }
        catch { }
        finally
        {
            _pipOpening = null;
            _pipOpeningVideo = false;
        }
    }

    /// <summary>
    /// The right-click menu's Picture in picture, on a video, opens Drift's player: the engine's own
    /// item would open Chromium's window, which Drift never shows.
    /// </summary>
    private void PictureInPictureItem(CoreWebView2 core, CoreWebView2ContextMenuRequestedEventArgs e, BrowserTab? tab)
    {
        var items = e.MenuItems;
        for (var i = 0; i < items.Count; i++)
        {
            if (!items[i].Name.Contains("pictureinpicture", StringComparison.OrdinalIgnoreCase)) continue;
            var label = items[i].Label;
            items.RemoveAt(i);
            if (tab is null) return;
            var item = core.Environment.CreateContextMenuItem(label, null, CoreWebView2ContextMenuItemKind.Command);
            item.CustomItemSelected += (_, _) => DispatcherQueue.TryEnqueue(() => _ = FloatVideoAsync(tab, "window.__driftPip && window.__driftPip.floatPressed()"));
            items.Insert(i, item);
            return;
        }
    }

    /// <summary>
    /// Page side: notes when each video last started playing, and whether the page has a
    /// media-session "enterpictureinpicture" handler (a meeting floating itself); reports entering
    /// and leaving picture-in-picture, leaving with whether the video plays on (Back to tab) or not
    /// (Close). window.__driftPip lists the videos and floats one, or the page, or ends it; Drift
    /// calls it through DevTools, with a user gesture, since picture-in-picture needs one.
    /// A page's own floating window (Document Picture-in-Picture, a meeting's) reports as "enter:page".
    /// </summary>
    private static string PipScript() => """
          const played = new WeakMap(); let clock = 0;
          // A video starting: Drift gets a floating player's window ready, so it opens at once (PlayerWindow.Prepare).
          let saidPlaying = 0;
          document.addEventListener('play', (e) => {
            if (!(e.target instanceof HTMLVideoElement)) return;
            played.set(e.target, ++clock);
            if (Date.now() - saidPlaying > 10000) { saidPlaying = Date.now(); post(token + ':pip:playing'); }
          }, true);
          let floatsItself = null;
          try {
            const session = navigator.mediaSession;
            const set = session.setActionHandler.bind(session);
            session.setActionHandler = function (action, handler) {
              if (action === 'enterpictureinpicture') floatsItself = handler;
              return set(action, handler);
            };
          } catch { }
          document.addEventListener('enterpictureinpicture', () => post(token + ':pip:enter'), true);
          // The window's Close pauses the video only just after this event: look a moment later.
          document.addEventListener('leavepictureinpicture', (e) => {
            const video = e.target;
            setTimeout(() => post(token + ':pip:leave:' + (video.paused ? 0 : 1)), 150);
          }, true);
          // Drift's own player opening (not the page's own window): its "enter" is the player's.
          let opening = false;
          let request = null;
          if (window.documentPictureInPicture) {
            // Drift's told first, so it hosts the window that's about to be asked for (IsPipWindow).
            try {
              request = documentPictureInPicture.requestWindow.bind(documentPictureInPicture);
              documentPictureInPicture.requestWindow = function (options) { post(token + ':pip:asking'); return request(options); };
            } catch { }
            documentPictureInPicture.addEventListener('enter', (e) => {
              if (opening) return;
              post(token + ':pip:enter:page');
              e.window.addEventListener('pagehide', () => post(token + ':pip:leave:0'));
            });
          }
          __PLAYER__
          // Drift's player, always; Chromium's window only where the player can't be: a video it can't
          // draw (DRM, as on Netflix), a page without Document Picture-in-Picture (http), or the player
          // failing to open.
          const canFloat = (v) => !!request && !v.mediaKeys;
          const nativeRequest = HTMLVideoElement.prototype.requestPictureInPicture;
          const chromiums = (v) => nativeRequest.call(v).then(() => 'ok', (e) => e.name);
          const floatInPlayer = (v) => {
            if (player && player.video === v) return 'player';
            if (!canFloat(v)) return chromiums(v);
            return openPlayer(v).then(() => 'player', () => chromiums(v));
          };
          // A site's own picture-in-picture button (YouTube's) opens Drift's player too.
          const pipWindow = (v) => ({ width: v.videoWidth, height: v.videoHeight, onresize: null, addEventListener() { }, removeEventListener() { } });
          try {
            const proto = HTMLVideoElement.prototype;
            proto.requestPictureInPicture = function () {
              if (!canFloat(this)) return nativeRequest.call(this);
              if (player && player.video === this) return Promise.resolve(pipWindow(this));
              post(token + ':pip:asking:player');
              return openPlayer(this).then(() => pipWindow(this), () => nativeRequest.call(this));
            };
            const nativeElement = Object.getOwnPropertyDescriptor(Document.prototype, 'pictureInPictureElement');
            Object.defineProperty(Document.prototype, 'pictureInPictureElement', {
              configurable: true,
              get() { return this === document && player ? player.video : nativeElement ? nativeElement.get.call(this) : null; },
            });
            const nativeExit = Document.prototype.exitPictureInPicture;
            Document.prototype.exitPictureInPicture = function () {
              if (this === document && player) { player.end(); return Promise.resolve(); }
              return nativeExit.call(this);
            };
          } catch { }
          // The video last right-clicked, for the menu's Picture in picture.
          let pressedVideo = null;
          document.addEventListener('contextmenu', (e) => {
            if (!e.isTrusted) return;
            pressedVideo = e.composedPath().find((n) => n instanceof HTMLVideoElement) || null;
          }, true);
          const videos = () => [...document.querySelectorAll('video')];
          Object.defineProperty(window, '__driftPip', { value: Object.freeze({
            state: () => JSON.stringify({
              self: !!floatsItself,
              videos: videos().map((v) => {
                const r = v.getBoundingClientRect();
                return [!v.paused && !v.ended && v.readyState > 2, v.muted || v.volume === 0, r.width, r.height,
                        !v.disablePictureInPicture, played.get(v) || 0];
              }),
            }),
            float: (i) => {
              const v = videos()[i];
              return v ? floatInPlayer(v) : 'gone';
            },
            // The right-click menu's Picture in picture (MainWindow.PictureInPictureItem): the video right-clicked.
            floatPressed: () => pressedVideo && pressedVideo.isConnected ? floatInPlayer(pressedVideo) : 'gone',
            floatPage: () => { try { floatsItself?.({ action: 'enterpictureinpicture' }); return 'ok'; } catch (e) { return e.name; } },
            end: () => {
              if (player) player.end();
              else if (document.pictureInPictureElement) document.exitPictureInPicture();
              else if (window.documentPictureInPicture && documentPictureInPicture.window) documentPictureInPicture.window.close();
            },
          }) });
        """.Replace("__PLAYER__", PlayerScript());

    /// <summary>
    /// Drift's floating player: a Document Picture-in-Picture window (hosted in PlayerWindow) that
    /// draws the page's video, which stays where it is in the page, and has its own controls over it,
    /// shown while the pointer's over it or the video's paused. The video's drawn into a canvas: the
    /// engine stops drawing a video whose page is hidden, which it is once you've left its tab, or
    /// Drift's minimized, but it keeps decoding it, and a canvas can draw that.
    /// Close pauses the video, as Chromium's window's does; Back to tab leaves it playing ("leave:1").
    /// Drift ending it (you're back on the tab, or another tab's video floats) leaves it playing too,
    /// and says "leave:0", so nothing switches tabs.
    /// </summary>
    private static string PlayerScript() => """
          let player = null;
          const openPlayer = async (v) => {
            // Shaped like the video (PlayerWindow sizes it to fit).
            const vw = v.videoWidth || 16, vh = v.videoHeight || 9, fit = Math.min(400 / vw, 360 / vh);
            opening = true;
            let w;
            try { w = await request({ width: Math.max(1, Math.round(vw * fit)), height: Math.max(1, Math.round(vh * fit)) }); }
            finally { opening = false; }
            // Building it fails: no empty window left behind.
            try { build(v, w); }
            catch (e) { player = null; try { w.close(); } catch { } throw e; }
          };
          const build = (v, w) => {
            const d = w.document;
            // A stylesheet made in the window, not a <style>: a page's rules for styles in the page don't apply to it.
            const style = new w.CSSStyleSheet();
            style.replaceSync(`
              :root { color-scheme: dark; }
              * { box-sizing: border-box; }
              html, body { margin: 0; height: 100%; background: #000; overflow: hidden; color: #fff; cursor: default; user-select: none;
                font-family: 'Segoe UI Variable Text', 'Segoe UI', sans-serif; }
              body.idle { cursor: none; }
              canvas { position: fixed; inset: 0; width: 100%; height: 100%; display: block; }
              .ui { position: fixed; inset: 0; pointer-events: none; }
              /* Each piece fades on its own, never the layer they're in: a see-through ancestor cuts the buttons'
                 blur off from the video, and the engine didn't bring it back till a hover redrew them. */
              .shade, .bottom, button { opacity: 0; transition: opacity 160ms cubic-bezier(0.23, 1, 0.32, 1); }
              body.shown :is(.shade, .bottom, button) { opacity: 1; }
              body.shown :is(.top .buttons, .middle button, .bottom) { pointer-events: auto; }
              /* The whole video dims evenly while the controls show. */
              .shade { position: absolute; inset: 0; background: rgba(0, 0, 0, .4); pointer-events: none; }
              /* Close alone in the top-left corner; the sound and Back to tab in the top-right one. */
              .top { position: absolute; top: 0; left: 0; right: 0; display: flex; justify-content: space-between; padding: 8px 8px 0; pointer-events: none; }
              .top .buttons { display: flex; gap: 4px; pointer-events: none; }
              /* Back 10 seconds, play or pause, forward 10 seconds, in the middle of the picture, play the biggest.
                 Smaller in a short player, so they stay clear of the corners' buttons and the bar. */
              .middle { position: absolute; inset: 0; display: flex; align-items: center; justify-content: center; gap: 12px; pointer-events: none;
                --play: clamp(32px, calc(100vh - 100px), 64px); --skip: calc(var(--play) * .6875); }
              .middle .play { width: var(--play); height: var(--play); font-size: calc(var(--play) * .375); }
              .middle .skip { width: var(--skip); height: var(--skip); }
              .skip svg { width: calc(var(--skip) * .56); height: calc(var(--skip) * .56); overflow: visible; }
              /* The bar in a capsule across the bottom, as far in as the corners' buttons, the time so far at its left
                 end and the time left at its right. */
              .bottom { position: absolute; left: 10px; right: 10px; bottom: 10px; height: 32px; border-radius: 16px; padding: 0 12px;
                display: flex; align-items: center; gap: 10px; pointer-events: none; }
              /* Windows' dark acrylic: the video blurred behind, a grey tint, faint grain and a hairline edge. */
              /* Mostly see-through, so the icons stay white in both modes; the mode only tints it. */
              :is(button, .bottom) { border: 1px solid rgba(255, 255, 255, .12); color: #fff;
                background-color: rgba(32, 32, 32, .2); text-shadow: 0 0 6px rgba(0, 0, 0, .35);
                background-image: url("data:image/svg+xml;utf8,<svg xmlns='http://www.w3.org/2000/svg' width='64' height='64'><filter id='n'><feTurbulence type='fractalNoise' baseFrequency='.9' numOctaves='2' stitchTiles='stitch'/><feColorMatrix type='saturate' values='0'/></filter><rect width='64' height='64' filter='url(%23n)' opacity='.06'/></svg>");
                backdrop-filter: blur(24px) saturate(140%); }
              button { width: 32px; height: 32px; margin: 2px; padding: 0; border-radius: 50%;
                display: grid; place-items: center; font: 16px 'Segoe Fluent Icons', 'Segoe MDL2 Assets'; outline: none;
                transition: opacity 160ms cubic-bezier(0.23, 1, 0.32, 1), background-color 120ms ease; }
              button:hover { background-color: rgba(32, 32, 32, .34); }
              button:active { background-color: rgba(32, 32, 32, .26); color: rgba(255, 255, 255, .78); }
              /* A light tint in Windows' light mode, as Drift's own surfaces are. */
              @media (prefers-color-scheme: light) {
                :is(button, .bottom) { background-color: rgba(255, 255, 255, .16); border-color: rgba(255, 255, 255, .2); }
                button:hover { background-color: rgba(255, 255, 255, .28); }
                button:active { background-color: rgba(255, 255, 255, .2); }
              }
              button:focus-visible { box-shadow: 0 0 0 2px #fff; }
              /* Fluent's × fills more of its box than the other icons: smaller, it matches them. */
              button.close { font-size: 12px; }
              button.back { font-size: 14px; }
              /* Both times the same dim grey, small. */
              .now, .remaining { font-size: 11px; font-variant-numeric: tabular-nums; color: rgba(255, 255, 255, .6); white-space: nowrap; }
              .bar { position: relative; flex: 1; min-width: 0; height: 16px; cursor: pointer; touch-action: none; }
              /* A live stream: "Live" at the left, nothing to seek. */
              body.live :is(.skip, .bar, .remaining) { visibility: hidden; }
              .track { position: absolute; left: 0; right: 0; top: 6px; height: 4px; border-radius: 2px; overflow: hidden; background: rgba(255, 255, 255, .24); }
              .track > div { position: absolute; left: 0; top: 0; bottom: 0; width: 0; }
              .buffered { background: rgba(255, 255, 255, .36); }
              .played { background: #fff; }
              .thumb { position: absolute; top: 2px; left: 0; width: 12px; height: 12px; margin-left: -6px; border-radius: 50%; background: #fff;
                box-shadow: 0 1px 3px rgba(0, 0, 0, .4); opacity: 0; transform: scale(.5);
                transition: opacity 120ms cubic-bezier(0.23, 1, 0.32, 1), transform 120ms cubic-bezier(0.23, 1, 0.32, 1); }
              .bar:hover .thumb, .bar.dragging .thumb { opacity: 1; transform: none; }
              @media (prefers-reduced-motion: reduce) { .thumb { transform: none; } }
            `);
            d.adoptedStyleSheets = [style];
            // Built node by node: the window inherits the page's rules, and a page with Trusted Types
            // (YouTube) refuses HTML put in as text.
            const el = (tag, cls, ...kids) => { const e = d.createElement(tag); if (cls) e.className = cls; e.append(...kids); return e; };
            const button = (cls, label, glyph) => { const b = el('button', cls, glyph); b.title = label; b.setAttribute('aria-label', label); return b; };
            // A circling arrow with 10 in it, as Fluent has no such icon: going back, it turns the other way.
            const svg = (tag, attrs, ...kids) => {
              const e = d.createElementNS('http://www.w3.org/2000/svg', tag);
              for (const [k, val] of Object.entries(attrs)) e.setAttribute(k, val);
              e.append(...kids);
              return e;
            };
            const skip = (cls, label, back) => button('skip ' + cls, label, svg('svg', { viewBox: '0 0 24 24', 'aria-hidden': 'true' },
              svg('g', { fill: 'none', stroke: 'currentColor', 'stroke-width': '1.6', 'stroke-linecap': 'round', 'stroke-linejoin': 'round',
                  transform: back ? '' : 'translate(24 0) scale(-1 1)' },
                svg('path', { d: 'M12 3 A9 9 0 1 1 4.2 7.5' }), svg('path', { d: 'M14.4 0.6 L12 3 L14.4 5.4' })),
              svg('text', { x: '12', y: '12.6', 'text-anchor': 'middle', 'dominant-baseline': 'middle', fill: 'currentColor',
                'font-size': '8', 'font-weight': '600', 'font-family': "'Segoe UI Variable Text', 'Segoe UI', sans-serif" }, '10')));
            d.body.append(
              el('canvas'),
              el('div', 'ui', el('div', 'shade'),
                el('div', 'top', el('div', 'buttons', button('close', 'Close', '\uE8BB')),
                  el('div', 'buttons', el('button', 'mute'), button('back', 'Back to tab', '\uE73F'))),
                el('div', 'middle', skip('rewind', 'Back 10 seconds', true), el('button', 'play'), skip('forward', 'Forward 10 seconds', false)),
                el('div', 'bottom',
                  el('span', 'now'),
                  el('div', 'bar', el('div', 'track', el('div', 'buffered'), el('div', 'played')), el('div', 'thumb')),
                  el('span', 'remaining'))));
            const $ = (s) => d.querySelector(s);
            const canvas = $('canvas'), g = canvas.getContext('2d');
            const bar = $('.bar'), played = $('.played'), buffered = $('.buffered'), thumb = $('.thumb');
            const play = $('.play'), mute = $('.mute'), now = $('.now'), remaining = $('.remaining');
            const off = new AbortController(), on = { signal: off.signal };

            let ended = false;
            const end = (how) => {
              if (ended) return;
              ended = true;
              off.abort();
              player = null;
              if (how === 'close') v.pause();
              post(token + ':pip:leave:' + (how === 'back' ? 1 : 0));
              try { w.close(); } catch { }
            };
            player = { video: v, end: () => end('drift') };
            // Closed some other way (Alt+F4): as Close.
            w.addEventListener('pagehide', () => end('close'));

            // The controls: shown while the pointer moves over the window (or its top strip, which
            // Drift says: PlayerWindow), and while paused; hidden 2 seconds after it stops.
            let hideAt = 0, overStrip = false, dragging = false;
            const show = (ms = 2000) => { d.body.classList.add('shown'); d.body.classList.remove('idle'); hideAt = performance.now() + ms; };
            w.__driftHover = (over) => { overStrip = over; if (over) show(); };
            d.addEventListener('pointermove', () => show(), on);
            d.addEventListener('pointerleave', () => { hideAt = Math.min(hideAt, performance.now() + 300); }, on);
            const keepShowing = () => v.paused || overStrip || dragging || !!d.querySelector('button:focus-visible');

            const clock = (s) => {
              s = Math.max(0, Math.floor(s || 0));
              const h = Math.floor(s / 3600), m = Math.floor(s / 60) % 60, sec = String(s % 60).padStart(2, '0');
              return h ? h + ':' + String(m).padStart(2, '0') + ':' + sec : m + ':' + sec;
            };
            const live = () => !Number.isFinite(v.duration);
            const state = () => {
              play.textContent = v.paused ? '\uE768' : '\uE769';
              play.title = v.paused ? 'Play' : 'Pause';
              const silent = v.muted || v.volume === 0;
              mute.textContent = silent ? '\uE74F' : '\uE767';
              mute.title = silent ? 'Unmute' : 'Mute';
              d.body.classList.toggle('live', live());
            };
            for (const e of ['play', 'pause', 'volumechange', 'durationchange', 'emptied', 'loadedmetadata']) v.addEventListener(e, state, on);
            state();

            const toggle = () => { if (v.paused) v.play().catch(() => { }); else v.pause(); show(); };
            play.addEventListener('click', toggle, on);
            canvas.addEventListener('click', toggle, on);
            mute.addEventListener('click', () => { if (v.muted || v.volume === 0) { v.muted = false; if (v.volume === 0) v.volume = 0.5; } else v.muted = true; show(); }, on);
            $('.close').addEventListener('click', () => end('close'), on);
            const skipBy = (s) => { if (!live()) v.currentTime = Math.min(v.duration, Math.max(0, v.currentTime + s)); show(); };
            $('.rewind').addEventListener('click', () => skipBy(-10), on);
            $('.forward').addEventListener('click', () => skipBy(10), on);
            $('.back').addEventListener('click', () => end('back'), on);

            // Seeking: press or drag on the bar.
            const at = (e) => { const r = bar.getBoundingClientRect(); return Math.min(1, Math.max(0, (e.clientX - r.left) / r.width)) * v.duration; };
            let seekedAt = 0, wanted = null;
            const seek = (t, now) => { wanted = t; if (now || performance.now() - seekedAt > 120) { v.currentTime = t; seekedAt = performance.now(); } };
            bar.addEventListener('pointerdown', (e) => {
              if (e.button !== 0 || live()) return;
              dragging = true; bar.classList.add('dragging'); bar.setPointerCapture(e.pointerId); seek(at(e), true);
            }, on);
            bar.addEventListener('pointermove', (e) => { if (dragging) seek(at(e)); }, on);
            const stop = (e) => { if (!dragging) return; dragging = false; bar.classList.remove('dragging'); seek(at(e), true); wanted = null; };
            bar.addEventListener('pointerup', stop, on);
            bar.addEventListener('pointercancel', stop, on);

            d.addEventListener('keydown', (e) => {
              if (e.ctrlKey || e.altKey || e.metaKey) return;
              if (e.key === ' ' && e.target.tagName === 'BUTTON') return;
              if (e.key === ' ' || e.key === 'k') toggle();
              else if (e.key === 'ArrowLeft' && !live()) { v.currentTime = Math.max(0, v.currentTime - 5); show(); }
              else if (e.key === 'ArrowRight' && !live()) { v.currentTime = Math.min(v.duration, v.currentTime + 5); show(); }
              else if (e.key === 'm') mute.click();
              else return;
              e.preventDefault();
            }, on);

            // Each frame: the video (when there's a new picture or the window changed size), the bar and the clock.
            let drawnAt = -1, drawnW = 0, drawnH = 0, shownTime = '', announced = false, waited = 0, sentShape = 0;
            const frame = () => {
              if (ended) return;
              // The page took its video away (it moved on to something else).
              if (!v.isConnected) { end('gone'); return; }
              const W = Math.max(1, Math.round(w.innerWidth * w.devicePixelRatio)), H = Math.max(1, Math.round(w.innerHeight * w.devicePixelRatio));
              if (canvas.width !== W || canvas.height !== H) { canvas.width = W; canvas.height = H; }
              if (v.videoWidth && v.readyState >= 2 && (v.currentTime !== drawnAt || W !== drawnW || H !== drawnH)) {
                const s = Math.min(W / v.videoWidth, H / v.videoHeight), dw = v.videoWidth * s, dh = v.videoHeight * s;
                g.fillStyle = '#000'; g.fillRect(0, 0, W, H);
                g.drawImage(v, (W - dw) / 2, (H - dh) / 2, dw, dh);
                drawnAt = v.currentTime; drawnW = W; drawnH = H;
              }
              if (!live() && v.duration > 0) {
                const t = wanted ?? v.currentTime, part = Math.min(1, t / v.duration);
                played.style.width = thumb.style.left = (part * 100) + '%';
                let ahead = 0;
                for (let i = 0; i < v.buffered.length; i++) if (v.buffered.start(i) <= v.currentTime + 1) ahead = Math.max(ahead, v.buffered.end(i));
                buffered.style.width = (Math.min(1, ahead / v.duration) * 100) + '%';
              }
              // The time left with a true minus sign, as "−0:29".
              const t = wanted ?? v.currentTime;
              const text = live() ? 'Live' : clock(t) + ' −' + clock(v.duration - Math.floor(t || 0));
              if (text !== shownTime) {
                now.textContent = live() ? 'Live' : clock(t);
                remaining.textContent = live() ? '' : '−' + clock(v.duration - Math.floor(t || 0));
                shownTime = text;
              }
              // This page's clock, as hideAt is: the window's (the frame's time) started later.
              if (performance.now() > hideAt && !keepShowing() && d.body.classList.contains('shown')) { d.body.classList.remove('shown'); d.body.classList.add('idle'); }
              // Its first picture's drawn (or the video has none yet): Drift shows its window (PlayerWindow.RevealDrawn).
              // With the video's shape, which its window keeps (the size asked for above doesn't reach Drift), and
              // again whenever that changes (an ad before the video, say).
              const shape = v.videoWidth && v.videoHeight ? v.videoWidth / v.videoHeight : 0;
              if (!announced && (drawnAt >= 0 || ++waited > 20)) { announced = true; sentShape = shape; post(token + ':pip:enter:player:' + shape); }
              else if (announced && shape && Math.abs(shape - sentShape) > 0.01) { sentShape = shape; post(token + ':pip:shape:' + shape); }
              w.requestAnimationFrame(frame);
            };
            show(2500);
            w.requestAnimationFrame(frame);
          };
        """;

    /// <summary>You've left a tab: if it's playing a video, the video floats (AutoPip decides).</summary>
    private async Task FloatOnLeaveAsync(BrowserTab tab)
    {
        if (!Settings.Current.AutoPictureInPicture || AutoPip.IsOffFor(Settings.Current.AutoPipOffSites, tab.Url)
            || tab.View.CoreWebView2 is not { } core) return;
        try
        {
            if (await EvaluateAsync(core, "window.__driftPip && window.__driftPip.state()", gesture: false) is not { } state) return;
            using var json = JsonDocument.Parse(state.GetString() ?? "{}");
            var self = json.RootElement.GetProperty("self").GetBoolean();
            var videos = json.RootElement.GetProperty("videos").EnumerateArray().Select(v => new PageVideo(
                v[0].GetBoolean(), v[1].GetBoolean(), v[2].GetDouble(), v[3].GetDouble(), v[4].GetBoolean(), v[5].GetDouble())).ToList();
            var action = AutoPip.OnLeave(Settings.Current.AutoPictureInPicture, self, videos);
            // Back already, or the tab's going (unloaded or closed).
            // (Or still showing, beside the tab in front in a split.)
            if (action.Kind == PipKind.None || tab == _active || tab.View.Visibility == Visibility.Visible
                || tab.IsUnloaded || !AllTabs.Contains(tab)) return;
            _pipOpening = tab;
            _pipOpeningVideo = action.Kind == PipKind.Video;
            try
            {
                // One floating window at a time: Drift's player doesn't push another out, as Chromium's does.
                if (_pipTab is { } other && other != tab && AllTabs.Contains(other)) await EndPipAsync(other);
                await EvaluateAsync(core, action.Kind == PipKind.Video
                    ? $"window.__driftPip.float({action.Video})"
                    : "window.__driftPip.floatPage()", gesture: true);
            }
            finally
            {
                _pipOpening = null;
                _pipOpeningVideo = false;
            }
        }
        catch
        {
            // The page went away meanwhile, or wouldn't: it just doesn't float.
        }
    }

    /// <summary>Back on the tab whose video's floating: it's back in the page.</summary>
    private async Task EndPipAsync(BrowserTab tab)
    {
        if (tab.View.CoreWebView2 is not { } core) return;
        try { await EvaluateAsync(core, "window.__driftPip && window.__driftPip.end()", gesture: false); }
        catch { }
    }

    /// <summary>A video's width over its height, as the player sends it; none for a nonsense one.</summary>
    private static double? VideoShape(string text) =>
        double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var shape)
        && shape is > 0.1 and < 10 ? shape : null;

    /// <summary>A page went into picture-in-picture, or came out ("leave:1" still playing).</summary>
    private void OnPipMessage(BrowserTab tab, string message)
    {
        if (message == "playing")
        {
            if (Settings.Current.AutoPictureInPicture) PlayerWindow.Prepare(_private, EngineOf(tab).Id);
            return;
        }
        if (message is "asking" or "asking:player")
        {
            _pipAsked = (tab, DateTime.UtcNow, message == "asking:player");
            return;
        }
        // Drift's player's video changed shape: its window follows.
        if (message.StartsWith("shape:", StringComparison.Ordinal))
        {
            if (VideoShape(message["shape:".Length..]) is { } shape) PlayerWindow.ShapeTo(shape);
            return;
        }
        if (message.StartsWith("enter", StringComparison.Ordinal))
        {
            _pipTab = tab;
            // Chromium's own window shows a hidden tab's video; a page's own window needs the tab drawn.
            // Drift's player draws the video itself (PlayerScript).
            if (message.StartsWith("enter:player", StringComparison.Ordinal))
            {
                // It's drawn: its window, kept hidden till now, takes the video's shape and comes on screen (PlayerWindow).
                PlayerWindow.RevealDrawn(VideoShape(message["enter:player".Length..].TrimStart(':')));
                return;
            }
            if (message == "enter:page") KeepDrawing(tab, true);
            else if (tab.View.CoreWebView2 is { } core) Taskbar.HideBrowserPlayer(core.BrowserProcessId);
            return;
        }
        if (!message.StartsWith("leave:", StringComparison.Ordinal)) return;
        // Another tab's video floating (or on its way) pushed this one out: its "enter" came first,
        // since this "leave" waits a moment in the page.
        var taken = _pipTab is not null && _pipTab != tab && AllTabs.Contains(_pipTab)
            || _pipOpening is not null && _pipOpening != tab;
        if (_pipTab == tab) _pipTab = null;
        KeepDrawing(tab, false);
        if (AutoPip.WentBackToTab(stillPlaying: message == "leave:1", taken) && tab != _active && AllTabs.Contains(tab))
        {
            Activate(tab);
            BringToFront();
        }
    }

    /// <summary>
    /// A tab whose page floats itself (a meeting, in its own window) stays "shown", transparent and
    /// out of reach behind the tab in front: the engine stops drawing a hidden tab's video, and the
    /// window went black (Chromium's own video window is exempt). Back to normal when it stops floating.
    /// </summary>
    private void KeepDrawing(BrowserTab tab, bool floating)
    {
        if (tab == _active) floating = false;
        tab.View.Opacity = floating ? 0 : 1;
        tab.View.IsHitTestVisible = !floating;
        if (floating) tab.View.Visibility = Visibility.Visible;
        else if (tab != _active) tab.View.Visibility = Visibility.Collapsed;
    }

    /// <summary>Runs script in a page as if from the user (a user gesture), and returns its value.</summary>
    private static async Task<JsonElement?> EvaluateAsync(CoreWebView2 core, string expression, bool gesture)
    {
        var args = JsonSerializer.Serialize(new { expression, awaitPromise = true, returnByValue = true, userGesture = gesture });
        var reply = await core.CallDevToolsProtocolMethodAsync("Runtime.evaluate", args);
        using var json = JsonDocument.Parse(reply);
        return json.RootElement.TryGetProperty("result", out var result) && result.TryGetProperty("value", out var value)
            ? value.Clone()
            : null;
    }

    private void BringToFront()
    {
        if (AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter { State: Microsoft.UI.Windowing.OverlappedPresenterState.Minimized } presenter)
            presenter.Restore();
        Activate();
    }
}
