# Shared ViewModels, Scripts & UI Conventions (`Common.md`)

---

## Overview

Cross-cutting reference of presentation contracts in `LushThreads` — covering ViewModels in `LushThreads.Application/ViewModels/`, `16` client-side JavaScript files (`wwwroot/js/`), `12` CSS files (`wwwroot/css/`, including compiled Tailwind CSS v3), shared Razor partials/layouts, and storefront image/grid conventions.

---

## Folder Structure

```text
LushThreads/wwwroot/
├── img/
│   └── placeholder.svg                  # Branded local SVG fallback for missing product/banner images
├── js/
│   ├── external-login-popup.js          # Popup OAuth + postMessage origin check + RememberMe forwarding
│   ├── login.js                         # Input validation + spinner on submit
│   ├── register.js                      # Password confirmation match + submit spinner
│   ├── ResendCode.js                    # 60s countdown timer on #resendButton
│   ├── script.js                        # Product detail thumbnail switcher (#MainImg / .small-img)
│   ├── shared/
│   │   └── storefront-modals.js         # Shared Quick View, Size modal, notifications, normalizeSafeImageUrl
│   ├── customer/
│   │   ├── home.js                      # Brands, Categories, New Arrivals carousels + AJAX tabs
│   │   ├── shop.js                      # Paginated Shop grid AJAX + renderProducts
│   │   ├── catalog-actions.js           # Shared Add-to-Cart & catalog helpers
│   │   ├── cart-summary.js              # Payment method selection & checkout confirmation modal
│   │   └── profile-orders.js            # Customer order filtering & cancel confirmation
│   └── admin/
│       ├── category-index.js            # Admin category search/pagination
│       ├── order-details.js             # Order detail inline edit & status helpers
│       ├── order-index.js               # Admin order table search/filter
│       ├── product-index.js             # Admin product table search/pagination
│       └── user-index.js                # Admin user management table helpers
└── css/
    ├── tailwind.input.css               # Tailwind CSS v3 source entry
    ├── tailwind.output.css              # Precompiled & minified Tailwind output (Node-free deploy)
    ├── style.css, home.css, shop.css, catalog-shared.css
    ├── cart-summary.css, profile-orders.css, InProduct.css
    └── admin.css, admin-category.css, admin-product.css
```

---

## Key Frontend Architecture Decisions

1. **Compiled Tailwind CSS (`tailwindcss@3.4.17`):** Replaced runtime Tailwind Play CDN with build-time `tailwind.output.css`, eliminating runtime layout flicker and Node.js host dependencies.
2. **SRI-Pinned CDN Libraries:** Flowbite `3.1.2`, Chart.js `4.4.7`, SweetAlert2 `11.14.5`, and Cropper.js `1.5.12` include `integrity` and `crossorigin="anonymous"` attributes.
3. **Shared Storefront JS (`wwwroot/js/shared/storefront-modals.js`):**
   - Consolidates Quick View, Size Selection, Add-to-Cart AJAX (with antiforgery token), and toast notifications previously duplicated between `home.js` and `shop.js`.
   - `normalizeSafeImageUrl` normalizes Windows backslash database paths (`\img\products\...` -> `/img/products/...`) and blocks `javascript:`, `data:`, `//...`, and `..` traversal while falling back to `/img/placeholder.svg`.
4. **OAuth Remember Me Forwarding (`external-login-popup.js`):** Captures `#rememberMe?.checked` from `Login.cshtml` on external provider form submit (both popup and fallback redirect) and injects hidden `rememberMe` input so `AccountController.ExternalLogin` preserves persistence.
5. **Layout & Responsive Fixes:**
   - `_ProfileLayout.cshtml` explicitly sets `.mobile-menu { transform: none; }` inside `@media (min-width: 1024px)` so the desktop sidebar stays visible after `tailwind.output.css` loads.
   - `home.css`, `shop.css`, `catalog-shared.css`, `profile-orders.css`, and `cart-summary.css` use standard CSS `@media` / `@keyframes` rules, and `home.css` sizes `.banner-img` / `.banner-text` cleanly so Three Banners text never clips.
6. **Shared Partial:** `Areas/Customer/Views/Shared/_ProductModalsPartial.cshtml` centralizes Quick View and Size modal markup across storefront views.
