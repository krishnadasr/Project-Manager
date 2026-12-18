# Week 2 decisions

Judgement calls made while building. Each one has what, why and how to undo it. Items marked **later** are ideas parked for a future week.

| # | What | Why | How to undo |
|---|---|---|---|
| 1 | **later** (owner, 19 Dec): motion between nearby controls. (a) Tabs and segmented controls (project settings tabs, Board/List switch, filters): the selected highlight slides to the new tab and the content cross-fades. (b) Moving between neighbouring buttons (hover/focus in a toolbar or row actions): a shared highlight glides from one button to the next instead of jumping. Use the native View Transitions API / CSS transitions like the theme switch; no new dependency. Instant when `prefers-reduced-motion` is set. | Owner asked for it for a smoother feel; not in the Week 2 plan | Drop the item |
