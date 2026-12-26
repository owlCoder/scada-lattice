import type { ButtonHTMLAttributes } from 'react'
import { permissionLabels, type Permission } from './access'

type PermissionButtonProps = ButtonHTMLAttributes<HTMLButtonElement> & {
  permission: Permission
  can: (permission: Permission) => boolean
}

/**
 * A button that is disabled, with the reason, when the user's role does not allow the action.
 * Usage: const { can } = useProjectAccess(projectId)
 *        <PermissionButton permission="CommandExecute" can={can} onClick={send}>Start pump</PermissionButton>
 * This only helps the user; the server still rejects the request with 403.
 */
export function PermissionButton({ permission, can, disabled, title, children, ...rest }: PermissionButtonProps) {
  const allowed = can(permission)
  const reason = allowed ? title : 'Your role in this project does not allow this: ' + permissionLabels[permission] + '.'
  return <button type="button" {...rest} disabled={disabled || !allowed} title={reason}>{children}</button>
}
