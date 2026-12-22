import { describe, expect, it } from 'vitest'

import { changeAnswerHref, registrationPaths, registrationStepLinks } from './registrationLinks'

const step = { previous: '/previous', next: '/next' }

describe('registrationStepLinks', () => {
  it('links to the previous and next pages', async () => {
    expect(await registrationStepLinks(Promise.resolve({}), step)).toEqual({
      backHref: '/previous',
      continueHref: '/next',
    })
  })

  it('links back to check your answers when changing an answer', async () => {
    expect(
      await registrationStepLinks(Promise.resolve({ returnTo: 'check-your-answers' }), step),
    ).toEqual({
      backHref: registrationPaths.checkYourAnswers,
      continueHref: registrationPaths.checkYourAnswers,
    })
  })

  it.each([['task-list'], [['check-your-answers', 'check-your-answers']]])(
    'ignores any other returnTo value: %j',
    async (returnTo) => {
      expect(await registrationStepLinks(Promise.resolve({ returnTo }), step)).toEqual({
        backHref: '/previous',
        continueHref: '/next',
      })
    },
  )
})

describe('changeAnswerHref', () => {
  it('asks the page to return to check your answers', () => {
    expect(changeAnswerHref(registrationPaths.organisationName)).toBe(
      '/register/organisation/organisation-name?returnTo=check-your-answers',
    )
  })

  it('leads to the field when given one', () => {
    expect(changeAnswerHref(registrationPaths.yourDetails, 'championEmail')).toBe(
      '/register/organisation/your-details?returnTo=check-your-answers#championEmail',
    )
  })
})
