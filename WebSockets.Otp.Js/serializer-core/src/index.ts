export const MessageType = { response: 1, error: 2, event: 3 } as const
export type MessageType = typeof MessageType[keyof typeof MessageType]

export const WsErrorCode =
    {
        invalidPayload: 0,
        unknownRoute: 1,
        handlerFailed: 2,
        unauthorized: 3,
        rateLimited: 4,
        internal: 5
    } as const
export type WsErrorCode = typeof WsErrorCode[keyof typeof WsErrorCode]

export class WsError extends Error {
    public readonly key?: string
    public readonly id?: number

    constructor(
        public readonly code: WsErrorCode,
        message: string,
        opts?: { key?: string, id?: number }
    ) {
        super(message)
        this.name = "WsError"
        this.key = opts?.key
        this.id = opts?.id
        Object.setPrototypeOf(this, WsError.prototype)
    }
}

export const isWsError = (e: unknown): e is WsError => e instanceof WsError

export type ServerMessage =
    | { type: typeof MessageType.response; id: number; value: unknown }
    | { type: typeof MessageType.error; id: number; code: WsErrorCode; message: string }
    | { type: typeof MessageType.event; key: string; value: unknown }

export type RequestMessage<T> = { id?: number; key: string; value: T }

export type Encoded = string | ArrayBuffer | Uint8Array<ArrayBuffer>

export interface Serializer {
    readonly protocol: string
    serialize(data: unknown): Encoded
    deserialize(data: Encoded): unknown
}

export interface MessageSerializer extends Serializer {
    serializeRequest<T>(data: RequestMessage<T>): Encoded
    deserializeServer(data: Encoded): ServerMessage
}

const decoder = new TextDecoder()

function isServerMessage(v: unknown): v is ServerMessage {
    if (typeof v !== 'object' || v === null) return false

    const o = v as Record<string, unknown>
    switch (o.type) {
        case MessageType.response: return typeof o.id === 'number'
        case MessageType.error: return typeof o.id === 'number' && typeof o.code === 'number' && typeof o.message === 'string'
        case MessageType.event: return typeof o.key === 'string'
        default: return false
    }
}

export const jsonSerializer = (): MessageSerializer => {
    return {
        protocol: 'json',

        serialize: (data) => JSON.stringify(data),
        deserialize: (data) => JSON.parse(typeof data === "string" ? data : decoder.decode(data)),

        serializeRequest: (data) => {
            if (data.id) {
                return `{"id":${data.id},"key":"${data.key}","value":${JSON.stringify(data.value)}}`
            }
            return `{"key":"${data.key}","value":${JSON.stringify(data.value)}}`
        },
        deserializeServer: (data) => {
            const result = JSON.parse(typeof data === "string" ? data : decoder.decode(data))
            if (!isServerMessage(result)) {
                throw new Error(`invalid server message: json`)
            }
            return result
        }
    }
}