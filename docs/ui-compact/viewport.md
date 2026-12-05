# Compact UI viewport

The initial Windows CI audit passed at 96 DPI but its main-window images exposed clipped original controls on the runner's small desktop. This revision adds a scrollable central viewport with a DPI-scaled minimum content area, rebalances LUT/grain space and separates task controls from the status text. It preserves the existing control instances, events and configuration keys. The minimum-window scroll and footer checks now exercise the real form. This is a scroll fallback, not a completed adaptive layout; additional visual and DPI acceptance remains necessary.
