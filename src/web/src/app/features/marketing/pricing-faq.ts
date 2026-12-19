// The pricing page FAQ: shown on the page and, because it is shown, also sent as FAQPage JSON-LD. reviewed: false.
export const PRICING_FAQ: readonly { q: string; a: string }[] = [
  {
    q: 'What does “free during the beta” mean?',
    a: 'Billing is not switched on yet, so Pro and Business features cost nothing during the beta. Before billing starts, every workspace owner gets an email with the date and the price, and chooses a plan then.',
  },
  {
    q: 'Who counts as a user?',
    a: 'Everyone in the workspace plus pending invites. On the Free plan, invites stop at 10 users; nothing already in the workspace is removed.',
  },
  {
    q: 'Can I take my data with me?',
    a: 'Yes. Any user can download their own data as a JSON file from their profile, and can delete their account there too.',
  },
  {
    q: 'Is there a monthly price?',
    a: 'Prices are per user per month, billed yearly. A monthly option will be listed here when billing ships.',
  },
];
