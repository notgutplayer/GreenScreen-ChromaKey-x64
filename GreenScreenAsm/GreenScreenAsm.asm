; =============================================================================
; GreenScreenAsm.asm - x64 MASM AVX2 Chroma Key (Green Screen) Library
; =============================================================================
; Exported C ABI function:
;   void ProcessGreenScreen(
;       const uint8_t* fgData,   // RCX
;       const uint8_t* bgData,   // RDX
;       uint8_t*       outData,  // R8
;       int            width,    // R9D
;       int            rows,     // [RSP + 40] at entry
;       int            stride,   // [RSP + 48] at entry
;       int            threshold,// [RSP + 56] at entry
;       int            tolerance // [RSP + 64] at entry
;   )
;
; Algorithm (bit-exact with C++ reference, 24-bit BGR):
;   maxRB = max(R, B)
;   diff  = sat_sub_u8(G, maxRB)
;   green = (G >= threshold) && (diff > tolerance)
;   out   = green ? bg : fg
;
; Rules obeyed:
;   - Non-volatile GPRs (RBX, RSI, RDI, R12, R13) & XMM6-XMM11 preserved
;   - Stack 16-byte aligned
;   - Zero mutable globals (thread-safe up to 64+ concurrent threads)
;   - Pure AVX2 YMM main loop (8 pixels = 24 bytes/iter) + safe scalar tail
;   - No PINSRB / PEXTRB
;   - Mandatory vzeroupper before ret
; =============================================================================

OPTION CASEMAP:NONE

.const
ALIGN 16
; Replicate B channel (bytes 0, 3, 6, 9) across each 3-byte pixel in both 128-bit lanes
SHUF_B  BYTE 0, 0, 0,  3, 3, 3,  6, 6, 6,  9, 9, 9,  80h, 80h, 80h, 80h
        BYTE 0, 0, 0,  3, 3, 3,  6, 6, 6,  9, 9, 9,  80h, 80h, 80h, 80h

; Replicate G channel (bytes 1, 4, 7, 10) across each 3-byte pixel in both 128-bit lanes
SHUF_G  BYTE 1, 1, 1,  4, 4, 4,  7, 7, 7, 10,10,10,  80h, 80h, 80h, 80h
        BYTE 1, 1, 1,  4, 4, 4,  7, 7, 7, 10,10,10,  80h, 80h, 80h, 80h

; Replicate R channel (bytes 2, 5, 8, 11) across each 3-byte pixel in both 128-bit lanes
SHUF_R  BYTE 2, 2, 2,  5, 5, 5,  8, 8, 8, 11,11,11,  80h, 80h, 80h, 80h
        BYTE 2, 2, 2,  5, 5, 5,  8, 8, 8, 11,11,11,  80h, 80h, 80h, 80h

.code

ProcessGreenScreen PROC EXPORT
    ; --- Prologue: preserve non-volatile GPRs (5 pushes -> RSP is 16-byte aligned) ---
    push    rbx
    push    rsi
    push    rdi
    push    r12
    push    r13
    sub     rsp, 96                     ; space for XMM6..XMM11 (6 * 16 = 96, stays 16B aligned)

    vmovdqa xmmword ptr [rsp +  0], xmm6
    vmovdqa xmmword ptr [rsp + 16], xmm7
    vmovdqa xmmword ptr [rsp + 32], xmm8
    vmovdqa xmmword ptr [rsp + 48], xmm9
    vmovdqa xmmword ptr [rsp + 64], xmm10
    vmovdqa xmmword ptr [rsp + 80], xmm11

    ; Stack shift = 5 * 8 + 96 = 136 bytes:
    ;   rows      = [rsp + 176]
    ;   stride    = [rsp + 184]
    ;   threshold = [rsp + 192]
    ;   tolerance = [rsp + 200]

    ; --- Validate pointers and dimensions ---
    test    rcx, rcx
    jz      done
    test    rdx, rdx
    jz      done
    test    r8, r8
    jz      done

    movsxd  r9, r9d                     ; r9 = width (sign-extended)
    test    r9, r9
    jle     done

    movsxd  r10, dword ptr [rsp + 176]  ; r10 = rows
    test    r10, r10
    jle     done

    movsxd  r11, dword ptr [rsp + 184]  ; r11 = stride
    lea     rax, [r9 + r9 * 2]          ; rax = rowBytes = width * 3
    cmp     r11, rax
    jl      done

    ; --- Clamp threshold to [0, 255] ---
    mov     eax, dword ptr [rsp + 192]
    xor     ebx, ebx
    cmp     eax, 0
    cmovl   eax, ebx
    mov     ebx, 255
    cmp     eax, 255
    cmovg   eax, ebx
    mov     r12d, eax                   ; r12d = clamped threshold (0..255)

    ; --- Clamp tolerance to [0, 255] ---
    mov     eax, dword ptr [rsp + 200]
    xor     ebx, ebx
    cmp     eax, 0
    cmovl   eax, ebx
    mov     ebx, 255
    cmp     eax, 255
    cmovg   eax, ebx
    mov     r13d, eax                   ; r13d = clamped tolerance (0..255)

    ; --- Prepare AVX2 constants in YMM6..YMM11 ---
    vmovdqu ymm6, ymmword ptr [SHUF_B]
    vmovdqu ymm7, ymmword ptr [SHUF_G]
    vmovdqu ymm8, ymmword ptr [SHUF_R]

    vmovd        xmm9, r12d
    vpbroadcastb ymm9, xmm9             ; ymm9  = [threshold x 32]

    vmovd        xmm10, r13d
    vpbroadcastb ymm10, xmm10           ; ymm10 = [tolerance x 32]

    vpxor   ymm11, ymm11, ymm11         ; ymm11 = [0 x 32]

    ; Compute rowBytes = width * 3 into rbx, and vecLimit = rowBytes - 28 (safe for 28B load/store)
    lea     rbx, [r9 + r9 * 2]          ; rbx = rowBytes (width * 3)

    ; Preserve row base pointers:
    ;   rcx = fgRow
    ;   rdx = bgRow
    ;   r8  = outRow
    ;   r10 = remaining rows
    ;   r11 = stride

row_loop:
    xor     rsi, rsi                    ; rsi = byte offset within row

    ; Check if we have at least 28 bytes left (guarantees [rsi..rsi+27] stays inside rowBytes)
    mov     rdi, rbx
    sub     rdi, 28                     ; rdi = max safe offset for 8-pixel AVX2 block
    jl      tail_check

    ALIGN 16
avx2_loop:
    ; Load 8 foreground pixels: lower 128b = fg[rsi..rsi+15], upper 128b = fg[rsi+12..rsi+27]
    vmovdqu     xmm0, xmmword ptr [rcx + rsi]
    vinserti128 ymm0, ymm0, xmmword ptr [rcx + rsi + 12], 1

    ; Load 8 background pixels similarly
    vmovdqu     xmm1, xmmword ptr [rdx + rsi]
    vinserti128 ymm1, ymm1, xmmword ptr [rdx + rsi + 12], 1

    ; Broadcast B, G, R of each pixel into its 3 byte lanes
    vpshufb     ymm2, ymm0, ymm6        ; ymm2 = B
    vpshufb     ymm3, ymm0, ymm7        ; ymm3 = G
    vpshufb     ymm4, ymm0, ymm8        ; ymm4 = R

    ; maxRB = max(R, B); diff = sat_sub_u8(G, maxRB)
    vpmaxub     ymm2, ymm2, ymm4        ; ymm2 = max(B, R)
    vpsubusb    ymm2, ymm3, ymm2        ; ymm2 = sat_sub(G, max(R, B))

    ; cond1 = (G >= threshold)  <=>  sat_sub_u8(threshold, G) == 0
    vpsubusb    ymm4, ymm9, ymm3
    vpcmpeqb    ymm4, ymm4, ymm11       ; ymm4 = 0xFF if G >= threshold else 0x00

    ; notCond2 = (diff <= tolerance)  <=>  sat_sub_u8(diff, tolerance) == 0
    vpsubusb    ymm2, ymm2, ymm10
    vpcmpeqb    ymm2, ymm2, ymm11       ; ymm2 = 0xFF if diff <= tolerance else 0x00

    ; mask = (~notCond2) & cond1  ->  0xFF where pixel is green background
    vpandn      ymm5, ymm2, ymm4

    ; Blend fg and bg using per-byte mask
    vpblendvb   ymm0, ymm0, ymm1, ymm5

    ; Store lower 16 bytes (0..15) then upper 16 bytes (12..27) - bytes 24..27 overwritten by next iter/tail
    vmovdqu     xmmword ptr [r8 + rsi], xmm0
    vextracti128 xmmword ptr [r8 + rsi + 12], ymm0, 1

    add     rsi, 24                     ; advance by 8 pixels (24 bytes)
    cmp     rsi, rdi
    jle     avx2_loop

tail_check:
    cmp     rsi, rbx
    jge     next_row

    ALIGN 16
tail_loop:
    movzx   eax, byte ptr [rcx + rsi]       ; B
    movzx   r9d, byte ptr [rcx + rsi + 1]   ; G
    movzx   edi, byte ptr [rcx + rsi + 2]   ; R

    ; maxRB = max(B, R)
    cmp     eax, edi
    cmovl   eax, edi                        ; eax = max(B, R)

    ; diff = sat_sub(G, maxRB)
    mov     edi, r9d
    sub     edi, eax
    mov     eax, 0
    cmovl   edi, eax                        ; edi = diff (0..255)

    ; Check (G >= threshold) && (diff > tolerance)
    cmp     r9d, r12d
    jl      tail_copy_fg
    cmp     edi, r13d
    jle     tail_copy_fg

    ; Copy BG pixel
    mov     al, byte ptr [rdx + rsi]
    mov     byte ptr [r8 + rsi], al
    mov     al, byte ptr [rdx + rsi + 1]
    mov     byte ptr [r8 + rsi + 1], al
    mov     al, byte ptr [rdx + rsi + 2]
    mov     byte ptr [r8 + rsi + 2], al
    jmp     tail_next

tail_copy_fg:
    mov     al, byte ptr [rcx + rsi]
    mov     byte ptr [r8 + rsi], al
    mov     al, byte ptr [rcx + rsi + 1]
    mov     byte ptr [r8 + rsi + 1], al
    mov     al, byte ptr [rcx + rsi + 2]
    mov     byte ptr [r8 + rsi + 2], al

tail_next:
    add     rsi, 3
    cmp     rsi, rbx
    jl      tail_loop

next_row:
    add     rcx, r11
    add     rdx, r11
    add     r8,  r11
    dec     r10
    jnz     row_loop

done:
    ; --- Epilogue: restore XMM6..XMM11, vzeroupper, restore GPRs ---
    vmovdqa xmm6,  xmmword ptr [rsp +  0]
    vmovdqa xmm7,  xmmword ptr [rsp + 16]
    vmovdqa xmm8,  xmmword ptr [rsp + 32]
    vmovdqa xmm9,  xmmword ptr [rsp + 48]
    vmovdqa xmm10, xmmword ptr [rsp + 64]
    vmovdqa xmm11, xmmword ptr [rsp + 80]

    vzeroupper

    add     rsp, 96
    pop     r13
    pop     r12
    pop     rdi
    pop     rsi
    pop     rbx
    ret
ProcessGreenScreen ENDP

END
