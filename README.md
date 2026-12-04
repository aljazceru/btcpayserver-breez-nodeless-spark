# BTCPayServer Breez Plugin

A BTCPayServer plugin that enables Lightning payments using Breez's nodeless SDK (Spark) as a Lightning backend, eliminating the need to run a full Lightning node.

## Overview

This plugin allows BTCPayServer merchants to accept Lightning payments through Breez's non-custodial, nodeless Lightning infrastructure. Instead of maintaining a Lightning node with liquidity and channel management, merchants can use Spark based Lightning node backend. 

## Features

- **Nodeless Lightning**: No need to run or maintain a Lightning node and deal with liquidity issues
- **Treasury management**: Automatically sweep funds to L1 or lightning address based on your configuration
- **Non-custodial**: You maintain control over your funds (on Spark)

## Treasury
![](./docs/1.png)

## Installation

Download and install the plugin from the GitHub releases:
https://github.com/aljazceru/btcpayserver-breez-nodeless-plugin/releases


## Requirements

- [BTCPayServer](https://github.com/btcpayserver/btcpayserver-docker)
- [BreezSDK API key](https://breez.technology/request-api-key/#contact-us-form-sdk)

Set a server-wide default key in **Server Settings → BreezSpark**. A store's own key takes precedence, followed by the saved server key and then the optional `BTCPAY_BREEZSPARK_APIKEY` environment variable. New connections pick up changes immediately; existing ones pick them up when they reconnect or BTCPay Server restarts.

The saved key is encrypted with BTCPay Server's ASP.NET Core Data Protection keys. Back up and restore those keys from the BTCPay Server data directory along with the database.
