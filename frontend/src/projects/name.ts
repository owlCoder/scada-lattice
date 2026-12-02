export function nameError(input: string) {
  const name = input.trim()
  if (!name) return 'Enter a project name.'
  const length = Array.from(name).length
  if (length < 3 || length > 100) return 'Use 3 to 100 characters.'
  if (/\p{Cc}/u.test(name)) return 'Remove control characters from the name.'
  return ''
}
