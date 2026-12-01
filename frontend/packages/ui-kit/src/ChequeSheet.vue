<script setup lang="ts">
/**
 * One cheque drawn at its real size: every box of the layout in millimetres from the cheque's top-right corner, its value inside it. The
 * scan of the cheque may be shown behind (layout screen, preview) or left out (printing on the real cheque). With `editable` the boxes
 * can be picked, dragged and resized by the layout screen, which owns the layout (events only).
 */
import { computed } from 'vue'
import type { ChequeFieldBox, ChequeLayout } from './chequeLayout'

const props = withDefaults(defineProps<{
  layout: ChequeLayout
  /** The text of each box, by its index in `layout.fields`. */
  values: string[]
  scanUrl?: string | null
  showScan?: boolean
  /** Draw the cheque's edge and each box's frame (layout screen, test print on plain paper). */
  outline?: boolean
  editable?: boolean
  selected?: number | null
}>(), { scanUrl: null, showScan: true, outline: false, editable: false, selected: null })
const emit = defineEmits<{ pick: [index: number, event: PointerEvent]; resize: [index: number, event: PointerEvent] }>()

const mm = (v: number) => `${v}mm`
const style = computed(() => ({ width: mm(props.layout.widthMm), height: mm(props.layout.heightMm) }))
const boxStyle = (b: ChequeFieldBox) => ({
  right: mm(b.x), top: mm(b.y), width: mm(b.width), height: mm(b.height), fontSize: `${b.fontSize}pt`, fontWeight: b.bold ? '700' : '400',
  textAlign: b.align === 'Right' ? 'right' : b.align === 'Left' ? 'left' : 'center',
  direction: b.field === 'GregorianDate' || b.field === 'AmountInEnglish' || b.field === 'PayeeAccount' ? 'ltr' : 'rtl',
}) as Record<string, string>
</script>

<template>
  <div :class="['tr-cheque', { outline, editable }]" :style="style" dir="rtl">
    <img v-if="showScan && scanUrl" class="scan" :src="scanUrl" alt="" draggable="false" />
    <div v-for="(b, i) in layout.fields" :key="i" :class="['box', { picked: selected === i }]" :style="boxStyle(b)"
         @pointerdown="editable && emit('pick', i, $event)">
      <span class="value">{{ values[i] ?? '' }}</span>
      <span v-if="editable && selected === i" class="grip" @pointerdown.stop="emit('resize', i, $event)" />
    </div>
  </div>
</template>

<style scoped>
.tr-cheque { position: relative; overflow: hidden; background: #fff; box-sizing: border-box; font-family: Vazirmatn, Tahoma, sans-serif; color: #111; }
.tr-cheque.outline { outline: .3mm dashed #7b8794; }
.scan { position: absolute; inset: 0; width: 100%; height: 100%; object-fit: fill; opacity: .9; pointer-events: none; user-select: none; }
.box { position: absolute; box-sizing: border-box; display: flex; align-items: center; overflow: hidden; line-height: 1.25; white-space: pre-wrap; }
.box .value { flex: 1; }
.outline .box { outline: .2mm dotted #1d4ed8; }
.editable .box { cursor: move; background: rgba(37, 99, 235, .06); touch-action: none; }
.editable .box.picked { outline: .4mm solid #1d4ed8; background: rgba(37, 99, 235, .14); z-index: 2; }
/* The resize grip at the box's lower-left corner (the box grows to the left and down; its top-right corner stays). */
.grip { position: absolute; left: 0; bottom: 0; width: 3mm; height: 3mm; background: #1d4ed8; cursor: nesw-resize; touch-action: none; }
</style>
