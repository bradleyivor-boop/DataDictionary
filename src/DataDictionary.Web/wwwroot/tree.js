// Keyboard support for the WAI-ARIA tree (Components/Shared/ObjectTreeView.razor).
// Event delegation on the document: nothing to attach or detach when Blazor re-renders the tree.
(function () {
    'use strict';

    function visibleItems(tree) {
        return Array.prototype.slice.call(tree.querySelectorAll('[role="treeitem"]'));
    }

    function level(item) {
        return parseInt(item.getAttribute('aria-level') || '1', 10);
    }

    function focusItem(item) {
        if (item) {
            item.focus();
        }
    }

    document.addEventListener('keydown', function (event) {
        var target = event.target;
        var item = target && target.closest ? target.closest('[role="treeitem"]') : null;
        var tree = item ? item.closest('[data-tree]') : null;
        if (!item || !tree || event.altKey || event.ctrlKey || event.metaKey) {
            return;
        }

        var items = visibleItems(tree);
        var index = items.indexOf(item);
        var expanded = item.getAttribute('aria-expanded');

        switch (event.key) {
            case 'ArrowDown':
                focusItem(items[index + 1]);
                break;
            case 'ArrowUp':
                focusItem(items[index - 1]);
                break;
            case 'Home':
                focusItem(items[0]);
                break;
            case 'End':
                focusItem(items[items.length - 1]);
                break;
            case 'ArrowRight':
                if (expanded === 'false') {
                    var openToggle = item.querySelector('[data-tree-toggle]');
                    if (openToggle) { openToggle.click(); }
                } else if (expanded === 'true') {
                    focusItem(items[index + 1]);
                }
                break;
            case 'ArrowLeft':
                if (expanded === 'true') {
                    var closeToggle = item.querySelector('[data-tree-toggle]');
                    if (closeToggle) { closeToggle.click(); }
                } else {
                    for (var i = index - 1; i >= 0; i--) {
                        if (level(items[i]) < level(item)) {
                            focusItem(items[i]);
                            break;
                        }
                    }
                }
                break;
            case 'Enter':
            case ' ':
                item.click();
                break;
            default:
                return;
        }

        event.preventDefault();
    });

    // One tab stop for the whole tree: the focused item becomes the one Tab returns to.
    document.addEventListener('focusin', function (event) {
        var item = event.target && event.target.closest ? event.target.closest('[role="treeitem"]') : null;
        var tree = item ? item.closest('[data-tree]') : null;
        if (!tree) {
            return;
        }

        visibleItems(tree).forEach(function (other) {
            other.setAttribute('tabindex', other === item ? '0' : '-1');
        });
    });

    // MudBlazor renders role="dialog" without a name. Point it at its own title so screen readers announce it (WCAG 4.1.2).
    function nameDialogs() {
        document.querySelectorAll('[role="dialog"]').forEach(function (dialog) {
            if (dialog.hasAttribute('aria-labelledby') || dialog.hasAttribute('aria-label')) {
                return;
            }

            var title = dialog.querySelector('.mud-dialog-title h1, .mud-dialog-title h2, .mud-dialog-title h3, .mud-dialog-title h4, .mud-dialog-title h5, .mud-dialog-title h6');
            if (title) {
                if (!title.id) {
                    title.id = 'dialog-title-' + Math.random().toString(36).slice(2, 10);
                }

                dialog.setAttribute('aria-labelledby', title.id);
                dialog.setAttribute('aria-modal', 'true');
            }
        });
    }

    new MutationObserver(nameDialogs).observe(document.documentElement, { childList: true, subtree: true });
})();
