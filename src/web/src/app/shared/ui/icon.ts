import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

/** Icon set from the design canvas (24px grid, 1.8 stroke). p = path d, c = circle cx cy r, r = rect x y w h rx. */
const ICONS = {
  myDay: 'c:12 12 4|p:M12 2v2M12 20v2M4.9 4.9l1.4 1.4M17.7 17.7l1.4 1.4M2 12h2M20 12h2M4.9 19.1l1.4-1.4M17.7 6.3l1.4-1.4',
  dashboard: 'r:3 3 7 9 2|r:14 3 7 5 2|r:14 12 7 9 2|r:3 16 7 5 2',
  projects: 'p:M3 7a2 2 0 0 1 2-2h4l2 2h8a2 2 0 0 1 2 2v8a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z',
  board: 'r:3 4 5 16 1.5|r:10 4 5 11 1.5|r:17 4 4 7 1.5',
  backlog: 'p:M8 6h13M8 12h13M8 18h13|c:4 6 1|c:4 12 1|c:4 18 1',
  releases:
    'p:M5 15c-1.5 1.3-2 5-2 5s3.7-.5 5-2c.8-.9.8-2.3-.1-3.1-.8-.8-2.2-.8-2.9.1z|p:M12 15l-3-3a22 22 0 0 1 2-4A13 13 0 0 1 22 2c0 2.7-.8 7.5-6 11a22 22 0 0 1-4 2z',
  qa: 'p:M9 11l3 3L22 4|p:M21 12v7a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h11',
  drive: 'p:M22 12H2M5.5 5.1L2 12v6a2 2 0 0 0 2 2h16a2 2 0 0 0 2-2v-6l-3.5-6.9A2 2 0 0 0 16.8 4H7.2a2 2 0 0 0-1.7 1.1z',
  people: 'c:12 8 4|p:M4 21v-1a6 6 0 0 1 6-6h4a6 6 0 0 1 6 6v1',
  workload: 'p:M17 21v-2a4 4 0 0 0-4-4H5a4 4 0 0 0-4 4v2|c:9 7 4|p:M23 21v-2a4 4 0 0 0-3-3.9M16 3.1a4 4 0 0 1 0 7.8',
  timesheet: 'c:12 12 9|p:M12 7v5l3 2',
  settings:
    'c:12 12 3|p:M19.4 15a1.7 1.7 0 0 0 .3 1.8l.1.1a2 2 0 1 1-2.8 2.8l-.1-.1a1.7 1.7 0 0 0-1.8-.3 1.7 1.7 0 0 0-1 1.5V21a2 2 0 1 1-4 0v-.1a1.7 1.7 0 0 0-1.1-1.5 1.7 1.7 0 0 0-1.8.3l-.1.1a2 2 0 1 1-2.8-2.8l.1-.1a1.7 1.7 0 0 0 .3-1.8 1.7 1.7 0 0 0-1.5-1H3a2 2 0 1 1 0-4h.1a1.7 1.7 0 0 0 1.5-1.1 1.7 1.7 0 0 0-.3-1.8l-.1-.1a2 2 0 1 1 2.8-2.8l.1.1a1.7 1.7 0 0 0 1.8.3H9a1.7 1.7 0 0 0 1-1.5V3a2 2 0 1 1 4 0v.1a1.7 1.7 0 0 0 1 1.5 1.7 1.7 0 0 0 1.8-.3l.1-.1a2 2 0 1 1 2.8 2.8l-.1.1a1.7 1.7 0 0 0-.3 1.8V9a1.7 1.7 0 0 0 1.5 1H21a2 2 0 1 1 0 4h-.1a1.7 1.7 0 0 0-1.5 1z',
  more: 'r:3 3 7 7 1.5|r:14 3 7 7 1.5|r:3 14 7 7 1.5|r:14 14 7 7 1.5',
  search: 'c:11 11 7|p:M21 21l-4.3-4.3',
  plus: 'p:M12 5v14M5 12h14',
  moon: 'p:M21 12.8A9 9 0 1 1 11.2 3a7 7 0 0 0 9.8 9.8z',
  sun: 'c:12 12 4|p:M12 2v2M12 20v2M4.9 4.9l1.4 1.4M17.7 17.7l1.4 1.4M2 12h2M20 12h2M4.9 19.1l1.4-1.4M17.7 6.3l1.4-1.4',
  bell: 'p:M18 8a6 6 0 0 0-12 0c0 7-3 9-3 9h18s-3-2-3-9M13.7 21a2 2 0 0 1-3.4 0',
  chevronDown: 'p:M6 9l6 6 6-6',
  chevronUp: 'p:M18 15l-6-6-6 6',
  chevronRight: 'p:M9 18l6-6-6-6',
  menu: 'p:M4 6h16M4 12h16M4 18h16',
  close: 'p:M18 6L6 18M6 6l12 12',
  check: 'p:M20 6L9 17l-5-5',
  edit: 'p:M12 20h9|p:M16.5 3.5a2.1 2.1 0 0 1 3 3L7 19l-4 1 1-4z',
  dots: 'c:5 12 1.2|c:12 12 1.2|c:19 12 1.2',
  workflow: 'r:3 3 6 6 1.5|r:15 15 6 6 1.5|p:M6 9v3a3 3 0 0 0 3 3h6',
  star: 'p:M12 2l3.1 6.3 6.9 1-5 4.9 1.2 6.8L12 17.8 5.8 21l1.2-6.8-5-4.9 6.9-1z',
  archive: 'p:M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4M7 10l5 5 5-5M12 15V3',
  calendar: 'r:3 4 18 18 2|p:M16 2v4M8 2v4M3 10h18',
  sliders: 'p:M4 21v-7M4 10V3M12 21v-9M12 8V3M20 21v-5M20 12V3M1 14h6M9 8h6M17 16h6',
  minus: 'p:M5 12h14',
  expand: 'p:M15 3h6v6M9 21H3v-6M21 3l-7 7M3 21l7-7',
  tag: 'p:M20.6 13.4l-7.2 7.2a2 2 0 0 1-2.8 0L2 12V2h10l8.6 8.6a2 2 0 0 1 0 2.8z|c:7 7 1',
  filter: 'p:M22 3H2l8 9.5V19l4 2v-8.5z',
  lock: 'r:5 11 14 10 2|p:M8 11V7a4 4 0 0 1 8 0v4',
  copy: 'r:9 9 12 12 2|p:M5 15H4a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2h9a2 2 0 0 1 2 2v1',
  flag: 'p:M4 15s1-1 4-1 5 2 8 2 4-1 4-1V3s-1 1-4 1-5-2-8-2-4 1-4 1zM4 22v-7',
  upload: 'p:M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4M17 8l-5-5-5 5M12 3v12',
  download: 'p:M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4M7 10l5 5 5-5M12 15V3',
  file: 'p:M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8z|p:M14 2v6h6',
  image: 'r:3 3 18 18 2|c:8.5 8.5 1.5|p:M21 15l-5-5L5 21',
  camera: 'p:M23 19a2 2 0 0 1-2 2H3a2 2 0 0 1-2-2V8a2 2 0 0 1 2-2h4l2-3h6l2 3h4a2 2 0 0 1 2 2z|c:12 13 4',
  paperclip: 'p:M21.4 11.1l-9.2 9.2a6 6 0 0 1-8.5-8.5l9.2-9.2a4 4 0 0 1 5.7 5.7l-9.2 9.2a2 2 0 0 1-2.8-2.8l8.5-8.5',
  link: 'p:M10 13a5 5 0 0 0 7.5.5l3-3a5 5 0 0 0-7-7l-1.7 1.7|p:M14 11a5 5 0 0 0-7.5-.5l-3 3a5 5 0 0 0 7 7l1.7-1.7',
  trash: 'p:M3 6h18M8 6V4a2 2 0 0 1 2-2h4a2 2 0 0 1 2 2v2M19 6l-1 14a2 2 0 0 1-2 2H8a2 2 0 0 1-2-2L5 6',
  restore: 'p:M3 12a9 9 0 1 0 3-6.7L3 8|p:M3 3v5h5',
  list: 'p:M8 6h13M8 12h13M8 18h13M3 6h.01M3 12h.01M3 18h.01',
  git: 'c:6 6 2|c:6 18 2|c:18 8 2|p:M6 8v8M18 10a6 6 0 0 1-6 6H8',
} as const;

export type IconName = keyof typeof ICONS;

interface Shape {
  kind: string;
  v: string[];
}

const parse = (spec: string): Shape[] =>
  spec.split('|').map((s) => {
    const [kind, rest] = [s[0], s.slice(2)];
    return { kind, v: kind === 'p' ? [rest] : rest.split(' ') };
  });

/** Decorative by default (aria-hidden); give icon-only buttons an aria-label. */
@Component({
  selector: 'app-icon',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { style: 'display:inline-flex;flex:none' },
  template: `
    <svg
      [attr.width]="size()"
      [attr.height]="size()"
      viewBox="0 0 24 24"
      fill="none"
      stroke="currentColor"
      [attr.stroke-width]="stroke()"
      stroke-linecap="round"
      stroke-linejoin="round"
      aria-hidden="true"
    >
      @for (s of shapes(); track $index) {
        @switch (s.kind) {
          @case ('p') {
            <svg:path [attr.d]="s.v[0]" />
          }
          @case ('c') {
            <svg:circle [attr.cx]="s.v[0]" [attr.cy]="s.v[1]" [attr.r]="s.v[2]" />
          }
          @case ('r') {
            <svg:rect [attr.x]="s.v[0]" [attr.y]="s.v[1]" [attr.width]="s.v[2]" [attr.height]="s.v[3]" [attr.rx]="s.v[4]" />
          }
        }
      }
    </svg>
  `,
})
export class Icon {
  /** Icon to draw. */
  readonly name = input.required<IconName>();
  /** Size in px. */
  readonly size = input(18);
  /** Line width. */
  readonly stroke = input(1.8);
  /** SVG shapes parsed from the icon's path data. */
  protected readonly shapes = computed(() => parse(ICONS[this.name()]));
}
