import { describe, expect, it } from 'vitest'
import { rebalance } from './payments'

// Owner's report no. 3 on the cloud treasury (30 Nov 2026), item 13: what is left of the request moves to the following cheques.
describe('rebalance', () => {
  it('gives the next cheque what the changed one leaves of the request', () => {
    expect(rebalance([1_000_000_000], 0, 1_200_000_000)).toEqual({ amounts: [1_000_000_000], add: 200_000_000 })
    expect(rebalance([1_000_000_000, 1_200_000_000], 0, 1_200_000_000)).toEqual({ amounts: [1_000_000_000, 200_000_000], add: 0 })
  })
  it('passes a smaller amount on in the same way, down the cheques', () => {
    // The second cheque is lowered to 150 million: a third one takes the 50 million left.
    expect(rebalance([1_000_000_000, 150_000_000], 1, 1_200_000_000)).toEqual({ amounts: [1_000_000_000, 150_000_000], add: 50_000_000 })
    // With a third cheque already there, it takes the rest less the cheques after it.
    expect(rebalance([600, 300, 0, 100], 1, 1_000)).toEqual({ amounts: [600, 300, 0, 100], add: 0 })
    expect(rebalance([500, 300, 0, 100], 0, 1_000)).toEqual({ amounts: [500, 400, 0, 100], add: 0 })
  })
  it('never makes a cheque negative and adds nothing when the request is covered', () => {
    expect(rebalance([1_300, 200], 0, 1_200)).toEqual({ amounts: [1_300, 0], add: 0 })
    expect(rebalance([1_200], 0, 1_200)).toEqual({ amounts: [1_200], add: 0 })
  })
})
