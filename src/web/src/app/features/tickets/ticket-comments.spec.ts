import { mentionParts, mentionedIds } from './ticket-comments';

describe('comment mentions', () => {
  const people = [
    { userId: 'u1', name: 'Asha K' },
    { userId: 'u2', name: 'Asha' },
  ];

  it('marks the longest matching name and keeps the rest as text', () => {
    expect(mentionParts('Hi @Asha K, see @Bob <b>', people)).toEqual([
      { text: 'Hi ', mention: false },
      { text: '@Asha K', mention: true },
      { text: ', see @Bob <b>', mention: false },
    ]);
  });

  it('sends only people still named in the text', () => {
    expect(mentionedIds('thanks @Asha K', people)).toEqual(['u1']); // not the other Asha
    expect(mentionedIds('@Asha and @Asha K', people)).toEqual(['u1', 'u2']);
    expect(mentionedIds('no one here', people)).toEqual([]);
  });
});
