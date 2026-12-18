namespace Nighthaven.World.Hosting;

// Shared by the world-only view, GM buttons and terminal. No caller supplies a URL or arbitrary request body.
internal static class NodConsoleApi
{
    internal const string Script = """
        const problems = {
          denied: ["Access denied", "Check the operator certificate and account permissions."],
          account_not_associated: ["Access denied", "Have the operator certificate linked to the correct account."],
          no_active_world_grant: ["Not authorized for this world", "Check the selected world and active GM grant."],
          missing_duty_capability: ["Access denied", "The current world grant lacks gm.duty."],
          unexpected_world: ["World changed", "Reopen the intended world from NOD before continuing."],
          authority_unavailable: ["GM authority unavailable", "Check the GM reader, MySQL TLS and authorization view."],
          authority_tls_failed: ["GM authority unavailable", "Check the MySQL certificate chain and its 127.0.0.1 address against the GM reader configuration."],
          authority_identity_mismatch: ["GM authority unavailable", "Verify the GM reader's server UUID, schema and account."],
          audit_unavailable: ["GM audit subsystem unavailable", "Check journal permissions, the last complete record and free space."],
          invalid_duty_session: ["Reauthentication or duty activation required", "Refresh status and enter duty again. A restart or another tab may have invalidated this session."],
          duty_session_expired: ["Duty session expired", "Enter duty again to continue."],
          invalid_duty_request: ["Invalid in-game duty request", "Request a fresh reference with /gm duty on from the linked game account."],
          passkey_required: ["Security key required", "Choose Verify security key on localhost, then retry the action."],
          command_rate_limited: ["Command rate limited", "Wait ten seconds before retrying."],
          command_in_progress: ["Command in progress", "Wait for the previous command to finish."],
          duty_capacity: ["Duty sessions full", "Wait for a session to end before retrying."],
          invalid_command_request: ["Invalid command request", "Reload the console and check the reference or command."],
          unsupported_command: ["Unsupported command", "Use help to list available commands."],
          endpoint: ["GM command endpoint unavailable", "Check the operator port and GM authority configuration."],
          timeout: ["Operator request timed out", "Check operator HTTPS and refresh status before retrying."],
          network: ["World connection unavailable", "Check the world, HTTPS listener and operator certificate."],
          malformed: ["Unexpected server response", "Refresh status and check the world server version."],
          failed: ["Operator request failed", "Check the world service and refresh status."]
        };

        // Never display arbitrary server text, exception messages or unrecognized codes.
        function receipt(response, data, code) {
          if (!response) return "";
          const id = [data?.request_id, data?.correlation_id, response.headers?.get("X-Nighthaven-Request-Id"),
            response.headers?.get("X-Request-Id"), response.headers?.get("X-Correlation-Id")]
            .find(value => typeof value === "string" &&
              /^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/i.test(value));
          return " HTTP " + response.status + (code ? " [" + code + "]" : "") + (id ? " · Request " + id : "");
        }

        class OperatorError extends Error {
          constructor(kind, response, data, code) {
            const [label, action] = problems[kind];
            super(label + ". " + action + receipt(response, data, code));
            this.kind = kind;
            this.label = label;
          }
        }

        function rejected(command, response, data) {
          const http = response.status;
          const code = [data?.reason, data?.error].find(value =>
            typeof value === "string" && Object.hasOwn(problems, value));
          const fallback = http === 401 || http === 403 ? "denied" :
            http === 404 || http === 405 ? (command === "world_status" ? "network" : "endpoint") :
            http === 408 || http === 504 ? "timeout" : http === 429 ? "command_rate_limited" :
            http === 409 ? "command_in_progress" :
            http === 503 && command === "authorization" ? "authority_unavailable" : "failed";
          return new OperatorError(code || fallback, response, data, code);
        }

        let identity = null;
        async function request(command, token = null, reference = null) {
          let path;
          const options = { cache: "no-store", credentials: "same-origin", redirect: "error", mode: "same-origin" };
          switch (command) {
            case "world_status": path = "/internal/operator/status"; break;
            case "authorization": path = "/internal/operator/gm/status"; break;
            case "status": case "duty_on": case "duty_off": case "approve_native_duty": {
              const approval = command === "approve_native_duty";
              if (!identity || (approval ? !/^[0-9A-F]{8}$/.test(reference) : reference !== null))
                throw new OperatorError("invalid_command_request");
              path = "/internal/operator/gm/commands";
              options.method = "POST";
              options.headers = {
                "Content-Type": "application/json", "X-Nighthaven-Operator-Action": "gm-command",
                "X-Nighthaven-Expected-World": identity.world
              };
              if (token) options.headers["X-Nighthaven-Gm-Session"] = token;
              options.body = JSON.stringify(approval ? { command, reference } : { command });
              break;
            }
            default: throw new OperatorError("unsupported_command");
          }

          let response, data;
          try {
            options.signal = AbortSignal.timeout(8000);
            response = await fetch(path, options);
            data = await response.json();
          } catch (error) {
            if (error?.name === "TimeoutError" || options.signal?.aborted)
              throw new OperatorError("timeout", response);
            if (!response) throw new OperatorError("network");
            if (response.ok) throw new OperatorError("malformed", response);
          }
          if (!response.ok) throw rejected(command, response, data);
          const invalid = () => new OperatorError("malformed", response, data);
          if (data?.error != null || (command !== "duty_on" && data?.duty_token != null) ||
              typeof data?.world_id !== "string" || !/^[a-z][a-z0-9_]{0,63}$/.test(data.world_id) ||
              typeof data.operator_id !== "string" || !/^[A-Za-z0-9_-]{1,64}$/.test(data.operator_id) ||
              [data.world_id, data.operator_id].some(id => /^[0-9a-f]{64}$/i.test(id))) throw invalid();
          if (identity && (identity.world !== data.world_id || identity.operator !== data.operator_id))
            throw new OperatorError("unexpected_world", response, data);
          if (command === "world_status") {
            if (!["ready", "not_ready"].includes(data.status)) throw invalid();
            identity ??= { world: data.world_id, operator: data.operator_id };
          } else if (command === "authorization") {
            if (typeof data.role !== "string" || !/^[a-z0-9_.]{1,64}$/.test(data.role) ||
                !Array.isArray(data.capabilities) || !data.capabilities.every(code => typeof code === "string"))
              throw invalid();
            if (!data.capabilities.includes("gm.duty"))
              throw new OperatorError("missing_duty_capability", response, data);
          } else if (typeof data.on_duty !== "boolean" ||
              (command === "status" && data.on_duty && !token) ||
              (command === "duty_off" && data.on_duty) ||
              (["duty_on", "approve_native_duty"].includes(command) && !data.on_duty)) throw invalid();
          return { data, detail: receipt(response, data), invalid };
        }
        """;
}
