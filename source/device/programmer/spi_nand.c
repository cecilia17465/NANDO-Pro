/*  Copyright (C) 2020 NANDO authors
 *  This program is free software; you can redistribute it and/or modify
 *  it under the terms of the GNU General Public License version 3.
 */

#include "spi_nand.h"
#include <stm32f10x.h>

#define SPI_NAND_CS_PIN GPIO_Pin_4
#define SPI_NAND_SCK_PIN GPIO_Pin_5
#define SPI_NAND_MISO_PIN GPIO_Pin_6
#define SPI_NAND_MOSI_PIN GPIO_Pin_7

#define SPI_NAND_DUMMY_BYTE 0xA5
#define SPI_NAND_READY 0
#define SPI_NAND_BUSY  1
#define SPI_NAND_TIMEOUT 2

#define SPI_NAND_BUF_BIT 0x08
#define SPI_NAND_ECC_BIT 0x10

typedef struct __attribute__((__packed__))
{
    uint8_t page_offset;
    uint8_t read_cmd;
    uint8_t read_id_cmd;
    uint8_t write_cmd;
    uint8_t write_en_cmd;
    uint8_t erase_cmd;
    uint8_t status_cmd;
    uint8_t busy_bit;
    uint8_t busy_state;
    uint8_t config_addr;
    uint8_t status_addr;
    uint8_t read_page_cmd;
    uint8_t program_exec_cmd;
    uint8_t write_status_cmd;
    uint32_t freq;
    uint32_t page_size;
} spi_nand_conf_t;

static spi_nand_conf_t spi_conf;

static void spi_nand_gpio_init()
{
    GPIO_InitTypeDef gpio_init;

    RCC_APB2PeriphClockCmd(RCC_APB2Periph_GPIOA, ENABLE);
    RCC_APB2PeriphClockCmd(RCC_APB2Periph_SPI1, ENABLE);

    gpio_init.GPIO_Pin = SPI_NAND_SCK_PIN;
    gpio_init.GPIO_Speed = GPIO_Speed_50MHz;
    gpio_init.GPIO_Mode = GPIO_Mode_AF_PP;
    GPIO_Init(GPIOA, &gpio_init);

    gpio_init.GPIO_Pin = SPI_NAND_MOSI_PIN;
    GPIO_Init(GPIOA, &gpio_init);

    gpio_init.GPIO_Pin = SPI_NAND_MISO_PIN;
    gpio_init.GPIO_Mode = GPIO_Mode_IN_FLOATING;
    GPIO_Init(GPIOA, &gpio_init);

    gpio_init.GPIO_Pin = SPI_NAND_CS_PIN;
    gpio_init.GPIO_Mode = GPIO_Mode_Out_PP;
    GPIO_Init(GPIOA, &gpio_init);
}

static void spi_nand_gpio_uninit()
{
    GPIO_InitTypeDef gpio_init;

    RCC_APB2PeriphClockCmd(RCC_APB2Periph_SPI1, DISABLE);

    gpio_init.GPIO_Pin = SPI_NAND_SCK_PIN;
    gpio_init.GPIO_Mode = GPIO_Mode_IN_FLOATING;
    GPIO_Init(GPIOA, &gpio_init);

    gpio_init.GPIO_Pin = SPI_NAND_MISO_PIN;
    GPIO_Init(GPIOA, &gpio_init);

    gpio_init.GPIO_Pin = SPI_NAND_MOSI_PIN;
    GPIO_Init(GPIOA, &gpio_init);

    gpio_init.GPIO_Pin = SPI_NAND_CS_PIN;
    GPIO_Init(GPIOA, &gpio_init);
}

static inline void spi_nand_select_chip()
{
    GPIO_ResetBits(GPIOA, SPI_NAND_CS_PIN);
}

static inline void spi_nand_deselect_chip()
{
    GPIO_SetBits(GPIOA, SPI_NAND_CS_PIN);
}

static uint16_t spi_nand_get_baud_rate_prescaler(uint32_t spi_freq_khz)
{
    uint32_t system_clock_khz = SystemCoreClock / 1000;

    if (spi_freq_khz >= system_clock_khz / 2)
        return SPI_BaudRatePrescaler_2;
    else if (spi_freq_khz >= system_clock_khz / 4)
        return SPI_BaudRatePrescaler_4;
    else if (spi_freq_khz >= system_clock_khz / 8)
        return SPI_BaudRatePrescaler_8;
    else if (spi_freq_khz >= system_clock_khz / 16)
        return SPI_BaudRatePrescaler_16;
    else if (spi_freq_khz >= system_clock_khz / 32)
        return SPI_BaudRatePrescaler_32;
    else if (spi_freq_khz >= system_clock_khz / 64)
        return SPI_BaudRatePrescaler_64;
    else if (spi_freq_khz >= system_clock_khz / 128)
        return SPI_BaudRatePrescaler_128;
    else
        return SPI_BaudRatePrescaler_256;
}

static uint8_t spi_nand_send_byte(uint8_t byte)
{
    while (SPI_I2S_GetFlagStatus(SPI1, SPI_I2S_FLAG_TXE) == RESET);
    SPI_I2S_SendData(SPI1, byte);
    while (SPI_I2S_GetFlagStatus(SPI1, SPI_I2S_FLAG_RXNE) == RESET);
    return SPI_I2S_ReceiveData(SPI1);
}

static inline uint8_t spi_nand_read_byte()
{
    return spi_nand_send_byte(SPI_NAND_DUMMY_BYTE);
}

static uint8_t spi_nand_read_register(uint8_t reg)
{
    uint8_t value;

    spi_nand_select_chip();
    spi_nand_send_byte(spi_conf.status_cmd);
    spi_nand_send_byte(reg);
    value = spi_nand_read_byte();
    spi_nand_deselect_chip();

    return value;
}

static void spi_nand_write_enable()
{
    if (spi_conf.write_en_cmd == 0xFF)
        return;

    spi_nand_select_chip();
    spi_nand_send_byte(spi_conf.write_en_cmd);
    spi_nand_deselect_chip();
}

static void spi_nand_write_register(uint8_t reg, uint8_t value)
{
    spi_nand_write_enable();
    spi_nand_select_chip();
    spi_nand_send_byte(spi_conf.write_status_cmd);
    spi_nand_send_byte(reg);
    spi_nand_send_byte(value);
    spi_nand_deselect_chip();
}

static int spi_nand_is_busy()
{
    uint8_t status = spi_nand_read_register(spi_conf.status_addr);
    uint8_t busy = (status >> spi_conf.busy_bit) & 1;

    return busy == (spi_conf.busy_state & 1);
}

static uint32_t spi_nand_wait_ready()
{
    uint32_t timeout = 0x1000000;

    while (timeout--)
    {
        if (!spi_nand_is_busy())
            return SPI_NAND_READY;
    }

    return SPI_NAND_TIMEOUT;
}

static int spi_nand_init(void *conf, uint32_t conf_size)
{
    SPI_InitTypeDef spi_init;
    uint8_t cfg;

    if (conf_size < sizeof(spi_nand_conf_t))
        return -1;
    spi_conf = *(spi_nand_conf_t *)conf;

    spi_nand_gpio_init();
    spi_nand_deselect_chip();

    spi_init.SPI_Direction = SPI_Direction_2Lines_FullDuplex;
    spi_init.SPI_Mode = SPI_Mode_Master;
    spi_init.SPI_DataSize = SPI_DataSize_8b;
    spi_init.SPI_CPOL = SPI_CPOL_High;
    spi_init.SPI_CPHA = SPI_CPHA_2Edge;
    spi_init.SPI_NSS = SPI_NSS_Soft;
    spi_init.SPI_BaudRatePrescaler =
        spi_nand_get_baud_rate_prescaler(spi_conf.freq);
    spi_init.SPI_FirstBit = SPI_FirstBit_MSB;
    spi_init.SPI_CRCPolynomial = 7;
    SPI_Init(SPI1, &spi_init);
    SPI_Cmd(SPI1, ENABLE);

    if (spi_nand_wait_ready() != SPI_NAND_READY)
        return -1;

    /* Use Buffer Read mode (BUF=1) so the host can read cache pages. */
    cfg = spi_nand_read_register(spi_conf.config_addr);
    if (!(cfg & SPI_NAND_BUF_BIT))
    {
        spi_nand_write_register(spi_conf.config_addr,
            cfg | SPI_NAND_BUF_BIT);
        if (spi_nand_wait_ready() != SPI_NAND_READY)
            return -1;
    }

    return 0;
}

static void spi_nand_uninit()
{
    spi_nand_gpio_uninit();
    SPI_Cmd(SPI1, DISABLE);
}

static void spi_nand_read_id(chip_id_t *chip_id)
{
    spi_nand_select_chip();
    spi_nand_send_byte(spi_conf.read_id_cmd);
    spi_nand_send_byte(SPI_NAND_DUMMY_BYTE);

    chip_id->maker_id = spi_nand_read_byte();
    chip_id->device_id = spi_nand_read_byte();
    chip_id->third_id = spi_nand_read_byte();
    chip_id->fourth_id = 0xFF;
    chip_id->fifth_id = 0xFF;

    spi_nand_deselect_chip();
}

static uint32_t spi_nand_page_read(uint32_t page)
{
    uint32_t row = (page << spi_conf.page_offset) & 0xFFFF;

    spi_nand_select_chip();
    spi_nand_send_byte(spi_conf.read_page_cmd);
    spi_nand_send_byte(SPI_NAND_DUMMY_BYTE);
    spi_nand_send_byte((row >> 8) & 0xFF);
    spi_nand_send_byte(row & 0xFF);
    spi_nand_deselect_chip();

    return spi_nand_wait_ready();
}

static uint32_t spi_nand_read_from_cache(uint8_t *buf, uint32_t column,
    uint32_t data_size)
{
    uint32_t i;

    spi_nand_select_chip();
    spi_nand_send_byte(spi_conf.read_cmd);
    spi_nand_send_byte((column >> 8) & 0xFF);
    spi_nand_send_byte(column & 0xFF);
    spi_nand_send_byte(SPI_NAND_DUMMY_BYTE);

    for (i = 0; i < data_size; i++)
        buf[i] = spi_nand_read_byte();

    spi_nand_deselect_chip();

    return SPI_NAND_READY;
}

static uint32_t spi_nand_read_data(uint8_t *buf, uint32_t page,
    uint32_t column, uint32_t data_size)
{
    uint32_t status = spi_nand_page_read(page);

    if (status != SPI_NAND_READY)
        return status;

    return spi_nand_read_from_cache(buf, column, data_size);
}

static uint32_t spi_nand_read_page(uint8_t *buf, uint32_t page,
    uint32_t page_size)
{
    return spi_nand_read_data(buf, page, 0, page_size);
}

static uint32_t spi_nand_read_spare_data(uint8_t *buf, uint32_t page,
    uint32_t offset, uint32_t data_size)
{
    return spi_nand_read_data(buf, page, spi_conf.page_size + offset,
        data_size);
}

static void spi_nand_write_page_async(uint8_t *buf, uint32_t page,
    uint32_t page_size)
{
    uint32_t i;
    uint32_t row = (page << spi_conf.page_offset) & 0xFFFF;

    spi_nand_wait_ready();
    spi_nand_write_enable();

    /* Program Data Load (Reset Buffer), column 0. */
    spi_nand_select_chip();
    spi_nand_send_byte(spi_conf.write_cmd);
    spi_nand_send_byte(0);
    spi_nand_send_byte(0);
    for (i = 0; i < page_size; i++)
        spi_nand_send_byte(buf[i]);
    spi_nand_deselect_chip();

    /* Program Execute for this page. */
    spi_nand_select_chip();
    spi_nand_send_byte(spi_conf.program_exec_cmd);
    spi_nand_send_byte(SPI_NAND_DUMMY_BYTE);
    spi_nand_send_byte((row >> 8) & 0xFF);
    spi_nand_send_byte(row & 0xFF);
    spi_nand_deselect_chip();

    spi_nand_wait_ready();
}

static uint32_t spi_nand_erase_block(uint32_t page)
{
    uint32_t row = (page << spi_conf.page_offset) & 0xFFFF;

    spi_nand_write_enable();
    spi_nand_select_chip();
    spi_nand_send_byte(spi_conf.erase_cmd);
    spi_nand_send_byte(SPI_NAND_DUMMY_BYTE);
    spi_nand_send_byte((row >> 8) & 0xFF);
    spi_nand_send_byte(row & 0xFF);
    spi_nand_deselect_chip();

    return spi_nand_wait_ready();
}

static uint32_t spi_nand_read_status()
{
    return spi_nand_is_busy() ? FLASH_STATUS_BUSY : FLASH_STATUS_READY;
}

static inline bool spi_nand_is_bb_supported()
{
    return true;
}

static uint32_t spi_nand_enable_hw_ecc(bool enable)
{
    uint8_t cfg = spi_nand_read_register(spi_conf.config_addr);
    uint8_t new_cfg = cfg & ~SPI_NAND_ECC_BIT;

    if (enable)
        new_cfg |= SPI_NAND_ECC_BIT;

    if (new_cfg != cfg)
    {
        spi_nand_write_register(spi_conf.config_addr, new_cfg);
        return spi_nand_wait_ready();
    }

    return spi_nand_wait_ready();
}

flash_hal_t hal_spi_nand =
{
    .init = spi_nand_init,
    .uninit = spi_nand_uninit,
    .read_id = spi_nand_read_id,
    .erase_block = spi_nand_erase_block,
    .read_page = spi_nand_read_page,
    .read_spare_data = spi_nand_read_spare_data,
    .write_page_async = spi_nand_write_page_async,
    .read_status = spi_nand_read_status,
    .is_bb_supported = spi_nand_is_bb_supported,
    .enable_hw_ecc = spi_nand_enable_hw_ecc
};
