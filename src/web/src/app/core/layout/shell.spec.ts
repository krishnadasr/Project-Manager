import { navUrl } from './shell';

describe('navUrl', () => {
  it('counts a project page as its own nav section', () => {
    expect(navUrl('/app/projects/p1?view=list')).toBe('/app/board');
    expect(navUrl('/app/projects/p1/backlog')).toBe('/app/backlog');
    expect(navUrl('/app/projects/p1/milestones/m1/readiness')).toBe('/app/releases');
    expect(navUrl('/app/projects/p1/qa/runs/r1')).toBe('/app/qa');
  });

  it('leaves the project list, the create page and settings under Projects', () => {
    for (const url of ['/app/projects', '/app/projects/new', '/app/projects/p1/settings/general', '/app/dashboard/deep-dive']) expect(navUrl(url)).toBe(url);
  });
});
