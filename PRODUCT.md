# Product

<!-- impeccable:product-schema 1 -->

## Platform

web

## Users

Vietnamese owners of small cafés and eateries evaluating ORKOI; existing buyers returning for licence retrieval; an operator handling historical orders.

## Product Purpose

Portal explains Windows POS plans and allows eligible customers to verify email, manage period licences and pay through PayOS when the subscription pilot is enabled. Existing customers must retain historical order lookup and licence downloads.

## Operating Context

The POS runs locally on Windows. Cash sales can work offline; PayOS verification needs a network. Website subscription checkout is pilot-gated and disabled by default. There is no offline Android cashier release. A verified email link is required before subscription checkout.

## Capabilities and Constraints

Prices are server-configured. Historical one-time licences stay valid although new one-time purchases are closed. Preserve account/verify, legacy lookup/download, admin reconciliation, and deployment/support instructions. Do not present a disabled pilot as a working payment flow, publish an unverified installer link, or imply a signed release exists.

## Brand Commitments

The public Portal brand is ORKOI (superseding ZANA on 2026-09-25). Existing issued licences, desktop product identity, installer publisher and data paths are not silently renamed. The owner previously chose the blue/cloud-white reference `_design/original-e78e275bedef606f4dd3e00b171e3023.webp`, disliked long generic marketing copy, and now requests a simple portal with only necessary pages. The interface language is Vietnamese.

## Evidence on Hand

Portal implementation lives under `src/Pos.Portal.Web`; tests under `tests/Pos.Portal.Web.Tests`. No approved customer testimonials or production screenshots are provided.

## Product Principles

- Keep the public journey short: understand, compare, request access, and find support.
- Keep existing owners' access intact even with pilot off.
- State availability and hardware/network limits honestly.
- Do not duplicate content across routes.
