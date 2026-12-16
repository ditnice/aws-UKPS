import { useForm } from '@tanstack/react-form'
import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { useState } from 'react'
import { afterEach, describe, expect, it, vi } from 'vitest'

import { AddAnother, AddAnotherProps } from './AddAnother'
import styles from './AddAnother.module.scss'

const defaultProps: AddAnotherProps<string> = {
  addItemLabel: 'add-item-label',
  removeItemLabel: 'remove-item-label',
  labelPrefix: 'label-prefix',
  hint: 'hint',
  field: {
    name: 'test-field',
    state: {
      value: ['1', '2', '3'],
      meta: { errors: [] },
    },
    pushValue: vi.fn(),
    removeValue: vi.fn(),
    setMeta: vi.fn(),
  },
  getSubfield: (name, subfieldRender) => {
    return subfieldRender({
      name,
      handleBlur: vi.fn(),
      state: { value: name, meta: { errors: [] } },
      handleChange: vi.fn(),
    })
  },
}

const renderComponent = (overrides?: Partial<AddAnotherProps<string>>) => {
  render(<AddAnother {...{ ...defaultProps, ...overrides }} />)
}

const getInputByLabelText = (labelText: string): HTMLInputElement => {
  const input = screen.getByLabelText(labelText)
  expect(input).toBeInstanceOf(HTMLInputElement)
  return input as HTMLInputElement
}

const singleItemField: AddAnotherProps<string>['field'] = {
  ...defaultProps.field,
  state: { value: ['1'], meta: { errors: [] } },
}

afterEach(cleanup)

describe('AddAnother', () => {
  it('renders without React prop warnings when there is no field error', () => {
    const consoleError = vi.spyOn(console, 'error')

    renderComponent()

    expect(consoleError).not.toHaveBeenCalled()
  })

  it('should render', () => {
    renderComponent()

    const input = screen.getByLabelText(`${defaultProps.labelPrefix} 1`)

    expect(input).toBeDefined()
  })

  it('should leave the input box at its default width when no width is given', () => {
    renderComponent()

    const box = getInputByLabelText(`${defaultProps.labelPrefix} 1`).closest(`.${styles.input}`)

    expect((box as HTMLElement).style.getPropertyValue('--input-basis')).toBe('')
  })

  it('should size the input box from the width it is given', () => {
    renderComponent({ inputWidth: 'one-half' })

    const box = getInputByLabelText(`${defaultProps.labelPrefix} 1`).closest(`.${styles.input}`)

    expect((box as HTMLElement).style.getPropertyValue('--input-basis')).toBe('50%')
  })

  it('should render an input for each value', () => {
    renderComponent()

    expect(getInputByLabelText('label-prefix 1')).toBeDefined()
    expect(getInputByLabelText('label-prefix 2')).toBeDefined()
    expect(getInputByLabelText('label-prefix 3')).toBeDefined()
  })

  it('should render each input with the expected name', () => {
    renderComponent()

    expect(getInputByLabelText('label-prefix 1').getAttribute('name')).toBe('test-field[0]')
    expect(getInputByLabelText('label-prefix 2').getAttribute('name')).toBe('test-field[1]')
    expect(getInputByLabelText('label-prefix 3').getAttribute('name')).toBe('test-field[2]')
  })

  it('should render each input with the expected value', () => {
    renderComponent()

    expect(getInputByLabelText('label-prefix 1').value).toBe('test-field[0]')
    expect(getInputByLabelText('label-prefix 2').value).toBe('test-field[1]')
    expect(getInputByLabelText('label-prefix 3').value).toBe('test-field[2]')
  })

  it('should render the hint above the first input and link it to that input only', () => {
    renderComponent()

    expect(screen.getByText('hint')).toBeInTheDocument()
    expect(getInputByLabelText('label-prefix 1')).toHaveAccessibleDescription('hint')
    expect(getInputByLabelText('label-prefix 2')).not.toHaveAccessibleDescription('hint')
  })

  it('should not number the label when there is only one item', () => {
    renderComponent({ field: singleItemField })

    expect(screen.getByLabelText('label-prefix')).toBeInTheDocument()
  })

  it('should not render a remove button when there is only one item', () => {
    renderComponent({ field: singleItemField })

    expect(
      screen.queryByRole('button', { name: new RegExp(defaultProps.removeItemLabel) }),
    ).not.toBeInTheDocument()
  })

  it('should render a remove button for the first item', () => {
    renderComponent()

    expect(screen.queryByTestId('remove-button-0')).toBeDefined()
  })

  it('should render a remove button for each subsequent item', () => {
    renderComponent()

    expect(screen.getByTestId('remove-button-1')).toBeDefined()
    expect(screen.getByTestId('remove-button-2')).toBeDefined()
  })

  it('should render the remove button with the configured label', () => {
    renderComponent()

    expect(screen.getByTestId('remove-button-1').textContent).toBe(
      `${defaultProps.removeItemLabel} label-prefix 2`,
    )
  })

  it('should give each remove button a distinct accessible name', () => {
    renderComponent()

    expect(screen.getByRole('button', { name: 'remove-item-label label-prefix 2' })).toBeDefined()
    expect(screen.getByRole('button', { name: 'remove-item-label label-prefix 3' })).toBeDefined()
  })

  it('should call removeValue with the item index when a remove button is clicked', () => {
    const removeValue = vi.fn()

    renderComponent({
      field: {
        ...defaultProps.field,
        removeValue,
      },
    })

    fireEvent.click(screen.getByTestId('remove-button-1'))

    expect(removeValue).toHaveBeenCalledWith(1)
  })

  it('should call removeValue with the correct index when removing the last item', () => {
    const removeValue = vi.fn()

    renderComponent({
      field: {
        ...defaultProps.field,
        removeValue,
      },
    })

    fireEvent.click(screen.getByTestId('remove-button-2'))

    expect(removeValue).toHaveBeenCalledWith(2)
  })

  it('should render the add button with the configured label', () => {
    renderComponent()

    expect(screen.getByTestId('add-item-button').textContent).toBe(defaultProps.addItemLabel)
  })

  it('should call pushValue with an empty string when the add button is clicked', () => {
    const pushValue = vi.fn()

    renderComponent({
      field: {
        ...defaultProps.field,
        pushValue,
      },
    })

    fireEvent.click(screen.getByTestId('add-item-button'))

    expect(pushValue).toHaveBeenCalledWith('')
  })

  it('should call pushValue only once when the add button is clicked once', () => {
    const pushValue = vi.fn()

    renderComponent({
      field: {
        ...defaultProps.field,
        pushValue,
      },
    })

    fireEvent.click(screen.getByTestId('add-item-button'))

    expect(pushValue).toHaveBeenCalledTimes(1)
  })

  it('should call subfield handleChange when an input changes', () => {
    const handleChange = vi.fn()

    const getSubfield: AddAnotherProps<string>['getSubfield'] = (name, subfieldRender) =>
      subfieldRender({
        name,
        handleBlur: vi.fn(),
        state: {
          value: name,
          meta: { errors: [] },
        },
        handleChange,
      })

    renderComponent({ getSubfield })

    fireEvent.change(screen.getByLabelText('label-prefix 2'), {
      target: { value: 'new value' },
    })

    expect(handleChange).toHaveBeenCalledWith('new value')
  })

  it('should clear the field API error when an input changes', () => {
    const setMeta = vi.fn()

    renderComponent({
      field: {
        ...defaultProps.field,
        setMeta,
      },
    })

    fireEvent.change(screen.getByLabelText('label-prefix 2'), {
      target: { value: 'new value' },
    })

    expect(setMeta).toHaveBeenCalledTimes(1)

    const updater = setMeta.mock.calls[0][0]
    expect(updater({ errorMap: { onSubmit: 'API error', onDynamic: 'client error' } })).toEqual({
      errorMap: { onSubmit: undefined, onDynamic: 'client error' },
    })
  })

  it('should call subfield handleBlur when an input loses focus', () => {
    const handleBlur = vi.fn()

    const getSubfield: AddAnotherProps<string>['getSubfield'] = (name, subfieldRender) =>
      subfieldRender({
        name,
        handleBlur,
        state: {
          value: name,
          meta: { errors: [] },
        },
        handleChange: vi.fn(),
      })

    renderComponent({ getSubfield })

    fireEvent.blur(screen.getByLabelText('label-prefix 1'))

    expect(handleBlur).toHaveBeenCalledTimes(1)
  })

  it('should render the field error', () => {
    renderComponent({
      field: {
        ...defaultProps.field,
        state: {
          ...defaultProps.field.state,
          meta: {
            errors: ['There is an error'],
          },
        },
      },
    })

    expect(screen.getByText('There is an error')).toBeDefined()
  })

  it('should show the field error in the error style, linked to every input', () => {
    renderComponent({
      field: {
        ...defaultProps.field,
        state: {
          ...defaultProps.field.state,
          meta: {
            errors: ['There is an error'],
          },
        },
      },
    })

    const message = screen.getByText('There is an error')
    expect(message.className).toBe('input__error')
    expect(message.id).toBe('test-field-error')

    for (const label of ['label-prefix 1', 'label-prefix 2', 'label-prefix 3']) {
      const input = screen.getByLabelText(label)
      expect(input.getAttribute('aria-invalid')).toBe('true')
      expect(input.getAttribute('aria-describedby')?.split(' ')).toContain(message.id)
    }
  })

  it('should not render an alert when there is no field error', () => {
    renderComponent()

    expect(screen.queryByRole('alert')).toBeNull()
  })

  it('should render a subfield error', () => {
    const getSubfield: AddAnotherProps<string>['getSubfield'] = (name, subfieldRender) =>
      subfieldRender({
        name,
        handleBlur: vi.fn(),
        state: {
          value: name,
          meta: {
            errors: ['Invalid value'],
          },
        },
        handleChange: vi.fn(),
      })

    renderComponent({ getSubfield })

    expect(screen.getAllByText('Invalid value')).toHaveLength(3)
  })

  it('should render an error state on an input when the subfield has an error', () => {
    const getSubfield: AddAnotherProps<string>['getSubfield'] = (name, subfieldRender) =>
      subfieldRender({
        name,
        handleBlur: vi.fn(),
        state: {
          value: name,
          meta: {
            errors: ['Invalid value'],
          },
        },
        handleChange: vi.fn(),
      })

    renderComponent({ getSubfield })

    expect(screen.getByLabelText('label-prefix 1').getAttribute('aria-invalid')).toBe('true')
  })

  it('should render no inputs when the field has no values', () => {
    renderComponent({
      field: {
        ...defaultProps.field,
        state: {
          value: [],
          meta: { errors: [] },
        },
      },
    })

    expect(screen.queryByLabelText('label-prefix')).toBeNull()
    expect(screen.getByTestId('add-item-button')).toBeDefined()
  })

  describe('focus', () => {
    const TanStackField = () => {
      const form = useForm({ defaultValues: { entries: ['a', 'b'] } })
      return (
        <form.Field name="entries" mode="array">
          {(field) => (
            <AddAnother
              {...defaultProps}
              field={field}
              getSubfield={(name, renderSubfield) => (
                <form.Field name={name}>{renderSubfield}</form.Field>
              )}
            />
          )}
        </form.Field>
      )
    }

    it('focuses each new input when a live TanStack array field updates synchronously', async () => {
      const user = userEvent.setup()
      render(<TanStackField />)

      await user.click(screen.getByRole('button', { name: 'add-item-label' }))
      expect(getInputByLabelText('label-prefix 3')).toHaveFocus()

      await user.click(screen.getByRole('button', { name: 'add-item-label' }))
      expect(getInputByLabelText('label-prefix 4')).toHaveFocus()
    })

    const Stateful = ({ legend }: { legend?: string }) => {
      const [values, setValues] = useState(['a', 'b'])
      return (
        <AddAnother
          {...defaultProps}
          legend={legend}
          title={legend ? undefined : 'Other names'}
          field={{
            ...defaultProps.field,
            state: { value: values, meta: { errors: [] } },
            pushValue: (value) => setValues((current) => [...current, value]),
            removeValue: (index) => setValues((current) => current.filter((_, i) => i !== index)),
          }}
          getSubfield={(name, subfieldRender) =>
            subfieldRender({
              name,
              handleBlur: vi.fn(),
              state: { value: '', meta: { errors: [] } },
              handleChange: vi.fn(),
            })
          }
        />
      )
    }

    it('focuses the new input when an item is added', () => {
      render(<Stateful />)

      fireEvent.click(screen.getByTestId('add-item-button'))

      expect(getInputByLabelText('label-prefix 3')).toHaveFocus()
    })

    it('focuses the title when an item is removed', () => {
      render(<Stateful />)

      fireEvent.click(screen.getByTestId('remove-button-1'))

      expect(screen.getByRole('heading', { name: 'Other names' })).toHaveFocus()
    })

    it('labels the list with a legend and focuses it when an item is removed', () => {
      render(<Stateful legend="Trial numbers" />)

      expect(screen.getByRole('group', { name: 'Trial numbers' })).toBeInTheDocument()
      fireEvent.click(screen.getByTestId('remove-button-0'))

      expect(screen.getByText('Trial numbers')).toHaveFocus()
    })

    it('hides item labels behind a legend unless the items have a label of their own', () => {
      const props = { ...defaultProps, field: singleItemField, legend: 'Trial numbers' }
      const labelIsHidden = (text: string) =>
        screen.getByText(text, { selector: 'label' }).closest(`.${styles.hiddenLabel}`) !== null
      const { rerender } = render(<AddAnother {...props} />)

      expect(labelIsHidden('label-prefix')).toBe(true)

      rerender(<AddAnother {...props} itemLabel="Trial number" />)

      expect(labelIsHidden('Trial number')).toBe(false)
      expect(getInputByLabelText('Trial number')).toBeInTheDocument()
    })

    it('ignores a blank item label', () => {
      render(
        <AddAnother
          {...defaultProps}
          field={singleItemField}
          itemLabel="  "
          legend="Trial numbers"
        />,
      )

      expect(
        screen.getByText('label-prefix', { selector: 'label' }).closest(`.${styles.hiddenLabel}`),
      ).not.toBeNull()
    })
  })
})

describe('AddAnother legend size', () => {
  it("shows the legend as lead text when asked, keeping the items' labels standard", () => {
    renderComponent({ legend: 'Numbers', legendSize: 'lead' })
    expect(screen.getByText('Numbers')).toHaveClass(styles.leadLegend)
    for (const label of document.querySelectorAll('label.input__label')) {
      expect(label).not.toHaveClass(styles.leadLegend)
    }
  })

  it('keeps the standard legend by default', () => {
    renderComponent({ legend: 'Numbers' })
    expect(screen.getByText('Numbers')).not.toHaveClass(styles.leadLegend)
  })
})
