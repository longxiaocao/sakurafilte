# SakuraFilter 备份调度容器
#
# 为什么需要它: Windows 计划任务默认 "只使用交互方式", 用户注销后 03:00 不会执行。
# 本容器常驻运行 crond, 不依赖 Windows 登录态, 作为第二个独立调度源。
# 与 Windows 任务错开时间 (03:00 / 03:20), 靠 backup-db.sh 的当日锁去重。
#
# 安全说明: 容器挂载 docker.sock 仅为执行 docker exec pg_dump / docker cp。
# docker.sock 等价于宿主机 root 权限, 本镜像仅运行仓库内受控脚本, 不暴露端口。

FROM alpine:3.20

# bash: 运行 backup-db.sh
# grep: 需 GNU grep 的 -P (读取 .env.prod 的 \K 正则); busybox grep 不支持
# docker-cli: 通过挂载的 docker.sock 调用宿主机 Docker daemon
# tzdata: 让 date +%Y%m%d 使用 Asia/Shanghai, 与宿主机时间一致
# cronie: 调度器 (Alpine 无 cron 包; busybox-cron 精度/日志较弱, 用 cronie)
# python3: 数据质量哨兵 check_data_quality.py (只用标准库 + docker CLI)
RUN apk add --no-cache bash grep coreutils sed docker-cli tzdata cronie python3 \
    && cp /usr/share/zoneinfo/Asia/Shanghai /etc/localtime \
    && echo "Asia/Shanghai" > /etc/timezone

COPY crontab /etc/crontabs/root
RUN chmod 600 /etc/crontabs/root

ENV TZ=Asia/Shanghai \
    PATH=/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin

# cronie 的 crond 用 -f 前台运行 (无 busybox 的 -l 日志级别参数)
CMD ["crond", "-f"]
